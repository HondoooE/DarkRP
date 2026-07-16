using System;

namespace VeloX;

/// <summary>
/// Electronic Stability Control (ESC / ESP / VDC).
///
/// Adaptive system that auto-calibrates to each vehicle's characteristics:
/// uses mass, wheelbase, and measured understeer gradient to scale intervention.
/// Light cars get gentle corrections; heavy SUVs get stronger authority.
///
/// Detects oversteer/understeer via yaw-rate error (actual vs bicycle-model desired).
/// Corrections are smooth and progressive — the driver should barely notice ESC
/// until they've clearly exceeded the car's limits.
/// </summary>
[Group( "VeloX/Electronic Aids" )]
[Title( "ESC – Stability Control" )]
public sealed class StabilityControl : VehicleElectronicAid
{
	public static bool GlobalEnabled { get; set; } = true;
	protected override bool IsGloballyEnabled => GlobalEnabled;
	public override string DisplayName => "ESC";

	/// <summary>Base dead zone (deg/s) — scaled by vehicle characteristics.</summary>
	[Property, Range( 1f, 15f )] public float BaseDeadZone { get; set; } = 6f;

	/// <summary>Base gain — auto-scaled by mass and wheelbase.</summary>
	[Property, Range( 5f, 80f )] public float BaseGain { get; set; } = 15f;

	/// <summary>Maximum corrective brake torque per wheel (N·m).</summary>
	[Property] public float MaxTorque { get; set; } = 3000f;

	/// <summary>Minimum speed (engine units) for ESC to engage.</summary>
	[Property] public float MinSpeed { get; set; } = 80f;

	/// <summary>Throttle cut during severe oversteer (0 – 1).</summary>
	[Property, Range( 0f, 0.6f )] public float ThrottleCut { get; set; } = 0.2f;

	private float _smoothYawError;
	private float _adaptiveGain;
	private float _adaptiveDeadZone;
	private bool _calibrated;

	private void Calibrate()
	{
		if ( _calibrated )
			return;
		_calibrated = true;

		// Scale by mass: heavier cars need more torque to rotate → more gain
		float mass = Vehicle.Body?.PhysicsBody?.Mass ?? 1500f;
		float massFactor = Math.Clamp( mass / 1500f, 0.6f, 2f );

		// Scale by wheelbase: longer wheelbase = more stable → less gain needed
		float wheelbase = Math.Max( Vehicle.Dimensions.y, 1f );
		float wbFactor = Math.Clamp( 2.5f / wheelbase, 0.7f, 1.5f );

		_adaptiveGain = BaseGain * massFactor * wbFactor;

		// Wider dead zone for heavier/longer cars (they're naturally more stable)
		_adaptiveDeadZone = BaseDeadZone * Math.Clamp( wheelbase / 2.5f, 0.8f, 1.5f );
	}

	protected override void OnEvaluate()
	{
		return;
		// garbage for now, needs tuning and testing


		Calibrate();

		var wheels = Vehicle.Wheels;
		if ( wheels is null || wheels.Count == 0 )
			return;

		if ( Vehicle.TotalSpeed < MinSpeed || !Vehicle.IsOnGround )
			return;

		float dt = Time.Delta;

		// --- Desired yaw rate (bicycle model) ---
		float speedMs = Vehicle.TotalSpeed.InchToMeter();
		float steerRad = Vehicle.SteerAngle.yaw.DegreeToRadian();
		float wheelbase = Math.Max( Vehicle.Dimensions.y, 0.5f );

		float desiredYawRate = 0f;
		if ( Math.Abs( steerRad ) > 0.001f )
			desiredYawRate = speedMs * MathF.Tan( steerRad ) / wheelbase;

		// --- Actual yaw rate ---
		float actualYawRate = Vehicle.Body.AngularVelocity.Dot( Vehicle.WorldRotation.Up ).InchToMeter();

		float yawErrorRadS = actualYawRate - desiredYawRate;
		float yawErrorDegS = MathX.RadianToDegree( yawErrorRadS );

		// Smooth — slower smoothing = less twitchy
		float smoothRate = Math.Clamp( 6f * dt, 0f, 0.6f );
		_smoothYawError = MathX.Lerp( _smoothYawError, yawErrorDegS, smoothRate );

		float absError = Math.Abs( _smoothYawError );
		if ( absError < _adaptiveDeadZone )
			return;

		IsActive = true;
		float errorSign = Math.Sign( _smoothYawError );

		// Progressive correction with soft onset
		float excess = absError - _adaptiveDeadZone;
		float correctionTorque = Math.Min( excess * _adaptiveGain, MaxTorque );

		// Speed scaling: gentler at low speed, full at high speed
		float speedFactor = Math.Clamp( (Vehicle.TotalSpeed - MinSpeed) / 400f, 0.15f, 1f );
		correctionTorque *= speedFactor;

		// Determine oversteer vs understeer
		bool isOversteer = (Math.Sign( yawErrorRadS ) == Math.Sign( steerRad )) || Math.Abs( steerRad ) < 0.01f;

		for ( int i = 0; i < wheels.Count; i++ )
		{
			var wheel = wheels[i];
			if ( !wheel.IsOnGround )
				continue;

			bool isLeftWheel = wheel.LocalPosition.y > 0;
			bool isFront = wheel.IsFront;

			bool shouldBrake;
			if ( isOversteer )
			{
				// Brake outside-front to reduce yaw
				bool isOutside = (errorSign > 0) ? !isLeftWheel : isLeftWheel;
				shouldBrake = isFront && isOutside;
			}
			else
			{
				// Brake inside-rear to tuck nose in
				bool isInside = (errorSign > 0) ? isLeftWheel : !isLeftWheel;
				shouldBrake = !isFront && isInside;
			}

			if ( shouldBrake )
			{
				wheel.BrakeTorque += correctionTorque;
			}
		}

		// Gentle throttle cut only during severe oversteer
		if ( isOversteer && excess > _adaptiveDeadZone * 3f && ThrottleCut > 0f )
		{
			float cutAmount = Math.Clamp( (excess - _adaptiveDeadZone * 3f) / 40f, 0f, ThrottleCut );
			foreach ( var wheel in wheels )
			{
				wheel.DriveTorque *= (1f - cutAmount);
			}
		}
	}
}
