using System;

namespace VeloX;

/// <summary>
/// Traction Control (TC).
///
/// Forza-style: intervenes only on clear wheelspin events — fast, decisive
/// torque cuts that release immediately once grip returns. Does NOT numb
/// the car during normal driving; only activates when a wheel is clearly
/// spinning beyond what the surface can handle.
///
/// Uses per-wheel slip ratio vs the best non-spinning reference wheel,
/// making it robust against body-speed inaccuracies on uneven terrain.
/// </summary>
[Group( "VeloX/Electronic Aids" )]
[Title( "TC – Traction Control" )]
public sealed class TractionControl : VehicleElectronicAid
{
	public static bool GlobalEnabled { get; set; } = true;
	protected override bool IsGloballyEnabled => GlobalEnabled;
	public override string DisplayName => "TC";

	/// <summary>
	/// Slip ratio threshold before TC kicks in.
	/// Below this the system is completely transparent.
	/// </summary>
	[Property, Range( 0.05f, 0.5f )] public float SlipThreshold { get; set; } = 0.12f;

	/// <summary>
	/// Maximum torque cut fraction (0 – 1). 1.0 = can cut 100% of drive torque.
	/// </summary>
	[Property, Range( 0.3f, 1f )] public float MaxCut { get; set; } = 0.95f;

	/// <summary>Minimum vehicle speed (engine units) to engage.</summary>
	[Property] public float MinSpeed { get; set; } = 10f;

	private float[] _cutState;

	protected override void OnEvaluate()
	{
		var wheels = Vehicle.Wheels;
		if ( wheels is null || wheels.Count == 0 )
			return;

		if ( _cutState is null || _cutState.Length != wheels.Count )
			_cutState = new float[wheels.Count];

		// TC only when driver is on throttle
		if ( Vehicle.Throttle <= 0.01f )
		{
			// Quickly release all cuts
			for ( int i = 0; i < _cutState.Length; i++ )
				_cutState[i] = 0f;
			return;
		}

		float dt = Time.Delta;

		// Reference speed: use body ground speed OR the slowest driven wheel,
		// whichever is higher — avoids false triggers on launch
		float bodySpeed = Math.Abs( Vehicle.ForwardSpeed ).InchToMeter();
		float refSpeed = Math.Max( bodySpeed, 1f );

		// Find the slowest grounded driven wheel as alternative reference
		float minDrivenWheelSpeed = float.MaxValue;
		for ( int i = 0; i < wheels.Count; i++ )
		{
			var w = wheels[i];
			if ( Math.Abs( w.DriveTorque ) < 0.1f || !w.IsOnGround )
				continue;
			float ws = Math.Abs( w.AngularVelocity ) * w.Radius;
			if ( ws < minDrivenWheelSpeed )
				minDrivenWheelSpeed = ws;
		}
		if ( minDrivenWheelSpeed < float.MaxValue )
			refSpeed = Math.Max( refSpeed, minDrivenWheelSpeed );

		// Fast attack, fast release — Forza feel
		float attackRate = 40f * dt;
		float releaseRate = 25f * dt;

		for ( int i = 0; i < wheels.Count; i++ )
		{
			var wheel = wheels[i];

			// Only act on driven wheels
			if ( Math.Abs( wheel.DriveTorque ) < 0.1f || !wheel.IsOnGround )
			{
				_cutState[i] = Math.Max( 0f, _cutState[i] - releaseRate );
				continue;
			}

			float wheelSpeed = Math.Abs( wheel.AngularVelocity ) * wheel.Radius;
			float slip = (wheelSpeed - refSpeed) / Math.Max( refSpeed, 0.5f );

			if ( slip > SlipThreshold )
			{
				// Hard proportional cut — ramps quickly to full
				float excess = (slip - SlipThreshold) / 0.25f;
				float targetCut = Math.Clamp( excess, 0f, MaxCut );
				_cutState[i] = Math.Min( _cutState[i] + attackRate, targetCut );
			}
			else
			{
				// Below threshold — release immediately
				_cutState[i] = Math.Max( 0f, _cutState[i] - releaseRate );
			}

			if ( _cutState[i] > 0.01f )
			{
				IsActive = true;
				wheel.DriveTorque *= (1f - _cutState[i]);
			}
		}
	}
}
