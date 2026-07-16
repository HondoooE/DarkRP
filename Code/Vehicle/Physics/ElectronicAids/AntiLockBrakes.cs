using System;

namespace VeloX;

/// <summary>
/// Anti-lock Braking System.
///
/// Prevents wheel lock-up under heavy braking by modulating brake torque
/// per-wheel. Uses a slip-ratio approach: when a wheel's longitudinal slip
/// exceeds the optimal window, brake pressure is pulsed — released, held,
/// or reapplied — to keep the tyre near peak braking grip.
///
/// Unlike the old binary on/off approach, this cycles through three phases
/// (release → hold → reapply) at a configurable frequency, producing the
/// characteristic ABS "pedal pulsing" that real systems exhibit.
/// </summary>
[Group( "VeloX/Electronic Aids" )]
[Title( "ABS – Anti-lock Brakes" )]
public sealed class AntiLockBrakes : VehicleElectronicAid
{
	public static bool GlobalEnabled { get; set; } = true;
	protected override bool IsGloballyEnabled => GlobalEnabled;
	public override string DisplayName => "ABS";

	/// <summary>Longitudinal slip ratio above which ABS begins intervention (0 – 1).</summary>
	[Property, Range( 0.05f, 0.5f )] public float SlipThreshold { get; set; } = 0.15f;

	/// <summary>
	/// How much of the original brake torque is retained during the release phase (0 – 1).
	/// Lower = more aggressive release = shorter stopping distance on ice,
	/// higher = more pedal feel on tarmac.
	/// </summary>
	[Property, Range( 0f, 0.6f )] public float ReleaseRetain { get; set; } = 0.12f;

	/// <summary>ABS cycle frequency in Hz (typical real car: 10 – 16 Hz).</summary>
	[Property, Range( 6f, 20f )] public float CycleRate { get; set; } = 14f;

	/// <summary>Minimum vehicle speed (engine units) for ABS to engage.</summary>
	[Property] public float MinSpeed { get; set; } = 15f;

	// Per-wheel phase tracking
	private float[] _phaseTimers;
	private int[] _phases; // 0 = release, 1 = hold, 2 = reapply

	protected override void OnEvaluate()
	{
		var wheels = Vehicle.Wheels;
		if ( wheels is null || wheels.Count == 0 )
			return;

		// Lazy-init per-wheel arrays
		if ( _phaseTimers is null || _phaseTimers.Length != wheels.Count )
		{
			_phaseTimers = new float[wheels.Count];
			_phases = new int[wheels.Count];
		}

		// ABS only when driver is braking, moving forward, above min speed
		if ( Vehicle.Brakes <= 0f || Vehicle.TotalSpeed < MinSpeed )
			return;

		// Don't fight the handbrake
		if ( Vehicle is VeloXCar car && car.Handbrake >= 0.1f )
			return;

		float dt = Time.Delta;
		float cyclePeriod = 1f / CycleRate;
		float phaseDuration = cyclePeriod / 3f;

		for ( int i = 0; i < wheels.Count; i++ )
		{
			var wheel = wheels[i];
			if ( !wheel.IsOnGround )
				continue;

			float absSlip = Math.Abs( wheel.LongitudinalSlip );

			if ( absSlip > SlipThreshold )
			{
				IsActive = true;

				// How far past the threshold — stronger intervention when deeper locked
				float overSlip = Math.Clamp( (absSlip - SlipThreshold) / (0.5f - SlipThreshold), 0f, 1f );

				// Advance phase timer — speed up cycle when deeply locked
				float cycleSpeed = 1f + overSlip * 2f;
				_phaseTimers[i] += dt * cycleSpeed;
				if ( _phaseTimers[i] >= phaseDuration )
				{
					_phaseTimers[i] -= phaseDuration;
					_phases[i] = (_phases[i] + 1) % 3;
				}

				// Base modulation per phase
				float modulation = _phases[i] switch
				{
					0 => ReleaseRetain,                     // release: minimal brake
					1 => 0.3f + ReleaseRetain * 0.5f,      // hold: light partial
					2 => 0.65f,                             // reapply: partial, never full
					_ => 1f
				};

				// Scale down further when deeply locked — more aggressive release
				modulation *= MathX.Lerp( 1f, 0.4f, overSlip );

				wheel.BrakeTorque *= modulation;
			}
			else
			{
				// Wheel within grip window — reset cycle
				_phaseTimers[i] = 0f;
				_phases[i] = 0;
			}
		}
	}
}
