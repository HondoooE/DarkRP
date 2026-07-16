using Sandbox;

namespace VeloX;

public abstract partial class VeloXBase
{

	[Property] protected float BrakeForce { get; set; } = 4500f;
	[Property] protected float HandbrakeForce { get; set; } = 35000f;

	private float _timeDelta;
	[Property] protected Vector3 InertiaOffset { get; set; } = new( 1, 1, 1 );
	[Property, Range( 0, 1 )] public float FrontBrakeBias { get; set; } = 0.65f;

	/// <summary>
	/// Core physics step: recalculates the inertia tensor from dimensions,
	/// ticks every wheel, then lets the engine push torque through the drivetrain.
	/// </summary>
	protected override void PhysicsSimulate()
	{
		if ( !Body.IsValid() || !Body.PhysicsBody.IsValid() )
			return;

		Wheels ??= FindWheels();
		if ( Wheels.Count == 0 )
			return;

		// Rebuild the inertia tensor each frame so runtime dimension/mass changes
		// take effect immediately. Uses the standard box-inertia formula scaled
		// into Source 2 inch-space (39.37² ≈ 1550).
		float m = Body.PhysicsBody.Mass;
		const float mToInSq = 39.37f * 39.37f;
		float dx = Dimensions.x, dy = Dimensions.y, dz = Dimensions.z;
		var tensor = new Vector3(
			(1f / 12f) * m * (dy * dy + dz * dz) * mToInSq,
			(1f / 12f) * m * (dx * dx + dz * dz) * mToInSq,
			(1f / 12f) * m * (dx * dx + dy * dy) * mToInSq
		);
		Body.PhysicsBody.SetInertiaTensor( tensor * InertiaOffset, Rotation.Identity );
		_timeDelta = Time.Delta;

		// Park-lock: damp velocity when no input at near-standstill
		if ( TotalSpeed < 10 && !AnyInput )
		{
			float parkDamp = 1f - Math.Min( 1f, 15f * _timeDelta );
			Body.Velocity *= parkDamp;
			Body.AngularVelocity *= parkDamp;
		}

		CombinedLoad = 0;

		foreach ( var v in Wheels )
			CombinedLoad += v.Fz;
		foreach ( var item in Wheels )
			UpdateWheel( item );

		// Drivetrain torque pass: engine -> clutch -> gearbox -> diff -> wheels
		Engine?.UpdateEngine( _timeDelta );

		// Electronic aids modify torques before they are consumed
		EvaluateElectronicAids();

		foreach ( var v in Wheels )
			v.DoPhysics( _timeDelta );
		foreach ( var v in Wheels )
			v.UpdateForce();
	}

	/// <summary>
	/// Per-wheel update: distributes brake torque using front/rear bias
	/// and applies an automatic parking brake at low speed when idle.
	/// </summary>
	private void UpdateWheel( VeloXWheel wheel )
	{
		float effectiveBrake = BrakeForce * BrakeForceMult * wheel.BrakeEfficiency;

		if ( wheel.IsFront )
		{
			wheel.BrakeTorque = SwappedBrakes * effectiveBrake * FrontBrakeBias * 2f;
			wheel.GripOffset = GripOffset;
		}
		else
		{
			wheel.BrakeTorque = SwappedBrakes * effectiveBrake * (1f - FrontBrakeBias) * 2f;
			wheel.BrakeTorque += Handbrake * HandbrakeForce;
			wheel.GripOffset = -GripOffset;
		}

		if ( LockAllWheelsWithParkingBrake && Handbrake > 0.5f )
			wheel.BrakeTorque = HandbrakeForce;

		if ( TotalSpeed < 25 && !AnyInput )
			wheel.BrakeTorque = HandbrakeForce;

		// Thermal update after torque is known
		wheel.UpdateBrakeHeat( _timeDelta, TotalSpeed, BrakeHeatCapacity );
	}
}
