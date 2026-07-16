using System;

namespace VeloX;

/// <summary>
/// Lean and balance physics for the motorcycle.
/// Uses a PD controller to apply roll torques that lean the bike
/// into turns. Gyroscopic stabilization keeps the bike upright at
/// speed, while a parking force prevents fall-over at standstill.
/// </summary>
public partial class VeloXMotorcycle
{
	[Property, FeatureEnabled( "Lean" )] public bool UseLean { get; set; } = true;
	[Property, Feature( "Lean" )] public float MaxLeanAngle { get; set; } = 45f;
	[Property, Feature( "Lean" )] public float LeanStiffness { get; set; } = 8f;
	[Property, Feature( "Lean" )] public float LeanDamping { get; set; } = 3f;
	[Property, Feature( "Lean" )] public float GyroscopeStrength { get; set; } = 12f;
	[Property, Feature( "Lean" )] public float ParkingStabilization { get; set; } = 6f;

	[Sync( SyncFlags.Interpolate )] public float CurrentLeanAngle { get; private set; }
	public bool IsWheelie { get; private set; }
	public bool IsStoppie { get; private set; }

	/// <summary>
	/// The lean angle the PD controller is targeting this frame (based on input).
	/// Used by the steering system so the wheel responds to rider intent immediately.
	/// </summary>
	private float targetLeanAngle;

	private void UpdateLean( float dt )
	{
		UpdateWheelieState();
		if ( !UseLean )
			return;

		float currentRoll = WorldRotation.Roll();
		float speedNorm = Math.Clamp( TotalSpeed / 800f, 0f, 1f );

		// Target lean angle: scales with speed — can't lean at standstill
		// Negated because positive SteeringAngle (right) requires negative roll (lean right) in Source 2
		float targetLean = -SteeringAngle * MaxLeanAngle * speedNorm;

		// At very low speed, sharply limit lean
		if ( TotalSpeed < 80f )
			targetLean *= TotalSpeed / 80f;

		targetLeanAngle = targetLean;

		// PD controller: proportional error + derivative damping
		float leanError = targetLean - currentRoll;
		float rollRate = Body.AngularVelocity.Dot( WorldRotation.Forward );
		float torque = leanError * LeanStiffness - rollRate * LeanDamping;

		// Gyroscopic stabilization: pull upright when no steering input
		if ( Math.Abs( SteeringAngle ) < 0.05f && IsOnGround )
			torque -= currentRoll * GyroscopeStrength * speedNorm;

		// Low-speed stabilization: prevent falling over at standstill
		if ( TotalSpeed < 200f && IsOnGround )
		{
			float stabilize = (1f - TotalSpeed / 200f) * ParkingStabilization;
			torque -= currentRoll * stabilize;
		}

		// Safety clamp: strong self-righting at extreme angles
		if ( Math.Abs( currentRoll ) > 70f && IsOnGround )
			torque -= currentRoll * 20f;

		Body.ApplyTorque( WorldRotation.Forward * torque * Body.PhysicsBody.Mass );
		CurrentLeanAngle = currentRoll;
	}

	private void UpdateWheelieState()
	{
		if ( Wheels.Count < 2 )
		{
			IsWheelie = false;
			IsStoppie = false;
			return;
		}

		bool frontOnGround = false;
		bool rearOnGround = false;

		for ( int i = 0; i < Wheels.Count; i++ )
		{
			if ( Wheels[i].IsFront )
				frontOnGround |= Wheels[i].IsOnGround;
			else
				rearOnGround |= Wheels[i].IsOnGround;
		}

		IsWheelie = rearOnGround && !frontOnGround;
		IsStoppie = frontOnGround && !rearOnGround;
	}
}
