using Sandbox;
using System;

namespace VeloX;

[Group( "VeloX" )]
public abstract partial class VehicleController : Component, IScenePhysicsEvents
{
	[Sync, Change( nameof( OnEngineIgnitionChange ) )]
	public bool EngineIgnition { get; set; }

	protected virtual void OnEngineIgnitionChange( bool oldvalue, bool newvalue ) { }


	[Property] public Vector3 AngularDrag { get; set; } = new( -0.1f, -0.1f, -3 );
	[Property] public float Mass { get; set; } = 900;
	[Property] public Vector3 Dimensions { get; set; } = new( 2f, 4.5f, 1.5f );
	[Property, Range( 0.9f, 1.1f )] public float OffsetMass { get; set; } = 1;
	[Property, Group( "Components" )] public Rigidbody Body { get; protected set; }
	[Property, Group( "Components" )] public Collider Collider { get; protected set; }

	[Sync( SyncFlags.Interpolate )] public Vector3 LocalVelocity { get; private set; }
	[Sync( SyncFlags.Interpolate )] public Vector3 Velocity { get; private set; }

	public float ForwardSpeed;
	public float TotalSpeed;
	public Vector3 InitMassCenter { get; private set; }

	protected override void OnStart()
	{
		base.OnStart();
		if ( Collider.IsValid() )
			Collider.Friction = 0.3f;
	}

	protected override void OnAwake()
	{
		if ( !Body.IsValid() )
			Body = Components.Get<Rigidbody>( FindMode.EverythingInSelf );

		if ( !Collider.IsValid() )
			Collider = Components.Get<Collider>( FindMode.EverythingInSelf );

		if ( !Body.IsValid() )
		{
			Log.Warning( $"[VeloX] {GameObject.Name} has no Rigidbody; vehicle physics tick disabled until one is assigned." );
			return;
		}

		InitMassCenter = Body.MassCenterOverride;
		Body.CollisionEventsEnabled = true;
		Body.CollisionUpdateEventsEnabled = true;
		Body.RigidbodyFlags = RigidbodyFlags.DisableCollisionSounds;
	}

	protected override void OnFixedUpdate()
	{
		if ( !Body.IsValid() )
			return;

		if ( !IsProxy )
		{
			LocalVelocity = WorldTransform.PointToLocal( WorldPosition + Body.Velocity );
			Velocity = Body.Velocity;
		}
		ForwardSpeed = LocalVelocity.x;

		TotalSpeed = LocalVelocity.Length;

		if ( IsProxy )
			return;

		Body.MassOverride = Mass * OffsetMass.Clamp( 0.9f, 1.1f );
	}

	void IScenePhysicsEvents.PrePhysicsStep()
	{
		if ( IsProxy )
			return;

		FixedUpdate();
	}

	protected virtual void FixedUpdate()
	{
		PhysicsSimulate();
	}

	protected virtual void PhysicsSimulate() { }
}
