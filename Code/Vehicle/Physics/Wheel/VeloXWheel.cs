
using System.Text.Json.Serialization;

namespace VeloX;

/// <summary>
/// Individual wheel component: handles suspension raycast, visual positioning,
/// and exposes tyre state (Fz, angular velocity, slip, etc.) consumed by the
/// friction model in <c>VeloXWheel.Friction.cs</c>.
/// Steering geometry includes a basic Ackermann approximation and caster trail.
/// </summary>
[Group( "VeloX" )]
[Title( "VeloX - Wheel" )]
public partial class VeloXWheel : Component
{
	[Property, Group( "Suspension" )] public float Radius { get; set; } = 0.35f;
	[Property, Group( "Suspension" )] public float Width { get; set; } = 0.1f;
	[Property] public float Mass { get; set; } = 5;
	[Property, Group( "Suspension" )] float RestLength { get; set; } = 0.22f;
	[Property, Group( "Suspension" )] public float SpringStiffness { get; set; } = 20000.0f;
	[Property, Group( "Suspension" )] float ReboundStiffness { get; set; } = 2200;
	[Property, Group( "Suspension" )] float CompressionStiffness { get; set; } = 2400;

	[Property, Group( "Traction" )] public TirePreset Tire { get; set; } = ResourceLibrary.Get<TirePreset>( "frictions/default.tire" );
	[Property, Group( "Traction" )] public float SurfaceGrip { get; set; } = 1f;
	[Property, Group( "Traction" )] public float SurfaceResistance { get; set; } = 0.05f;
	public bool AutoSimulate = true;


	public float BaseInertia => Mass * (Radius * Radius);
	[Property] public float Inertia { get; set; } = 1.5f;
	[Property] public bool IsFront { get; protected set; }
	[Property] public float SteerMultiplier { get; set; }

	public float RPM { get => AngularVelocity * 60f / MathF.Tau; set => AngularVelocity = value / (60 / MathF.Tau); }

	[Sync] private Vector3 StartPos { get; set; }
	private static Rotation CylinderOffset = Rotation.FromRoll( 90 );

	[Sync] public bool IsOnGround { get; private set; }


	[Property, ReadOnly, JsonIgnore] public float DriveTorque;
	[Property, ReadOnly, JsonIgnore] public float BrakeTorque;

	public float LengthOffset { get; set; }

	[Range( 0.95f, 1.08f )]
	public float StiffnessOffset { get; set; } = 1;
	private float _compression;
	public float Compression => _compression;

	[Sync( SyncFlags.Interpolate )] public float LastLength { get; protected set; } // meters
	public float Fz { get; protected set; }           // N
	public float AngularVelocity { get; protected set; } // rad/s
	[Sync( SyncFlags.Interpolate )] public float RollAngle { get; protected set; }

	[Property, Sync, Range( 0, 1 )] public float BrakeTemperature { get; private set; }
	public float BrakeEfficiency { get; private set; } = 1f;
	private const float MinBrakeEfficiency = 0.25f;
	private const float BrakeThermalMass = 8000f;       // J/°C — effective disc+pad thermal mass
	private const float MaxBrakeTemp = 800f;            // °C — maps to normalized 1.0
	private const float FadeOnsetTemp = 300f;           // °C — efficiency starts dropping
	private const float BaseCoolRate = 52f;             // W/°C — passive radiation + conduction
	private const float AirflowCoolCoeff = 1.35f;       // W/°C per m/s of vehicle speed

	internal void UpdateBrakeHeat( float dt, float vehicleSpeed, float heatCapacity )
	{
		float brakePower = MathF.Abs( BrakeTorque * AngularVelocity );

		float scaledThermalMass = BrakeThermalMass * heatCapacity;

		float tempRise = brakePower * dt / scaledThermalMass;

		float speedMs = vehicleSpeed.InchToMeter();
		float coolPower = (BaseCoolRate + AirflowCoolCoeff * speedMs) * (BrakeTemperature * MaxBrakeTemp);
		float tempDrop = coolPower * dt / scaledThermalMass;

		float absTemp = Math.Clamp( BrakeTemperature * MaxBrakeTemp + tempRise - tempDrop, 0f, MaxBrakeTemp );
		BrakeTemperature = absTemp / MaxBrakeTemp;

		float fadeRatio = Math.Clamp( (absTemp - FadeOnsetTemp) / (MaxBrakeTemp - FadeOnsetTemp), 0f, 1f );
		BrakeEfficiency = 1f - fadeRatio * (1f - MinBrakeEfficiency);
	}


	public VeloXBase Vehicle { get; private set; }
	[Sync] public Vector3 ContactNormal { get; protected set; }
	[Sync] public Vector3 ContactPosition { get; protected set; }
	public Surface ContactSurface { get; protected set; }
	public float Caster => Vehicle.Caster + Vehicle.CasterOffset;

	// TODO: nonlinear SAT curve based on slip angle, for more realistic lateral forces at high slip. Could be a simple cubic Bezier or something.
	//private static float Cubic( float t ) => (MathF.Pow( 1 - t, 3 ) * 0.03f) + (3 * MathF.Pow( 1 - t, 2 ) * t * 1.5f) + (3 * (1 - t) * MathF.Pow( t, 2 ) * 0.1f) + (MathF.Pow( t, 3 ) * -0.3f);
	//private static float EvaluateSAT( float slip ) => Cubic( MathF.Abs( slip ) / 90 ) * MathF.Sign( slip );
	//private float SATSlip => MathF.Acos( Math.Clamp( LateralSlip, -1, 1 ) ).RadianToDegree() - 90;
	Rotation TransformRotationSteer => Vehicle.WorldTransform.RotationToWorld(
		Rotation.From(
			Vehicle.SteerAngle.pitch,
			(Vehicle.SteerAngle.yaw + MathF.Pow( MathF.Sin( Vehicle.SteerAngle.yaw.DegreeToRadian() ), 2 ) * 15 // accerman
			* Math.Sign( LocalPosition.y )) * SteerMultiplier,
			Vehicle.SteerAngle.roll * Math.Sign( LocalPosition.y ) - Vehicle.SteerAngle.yaw / 270 * Caster * SteerMultiplier + (7 / 2 - (LastLength / RestLength) * 7) * Math.Sign( LocalPosition.y )
			)
		);

	protected override void OnAwake()
	{
		Vehicle = Components.Get<VeloXBase>( FindMode.EverythingInSelfAndAncestors );
		base.OnAwake();
		if ( StartPos.IsNearZeroLength )
			StartPos = LocalPosition;
		Inertia = BaseInertia;
	}

	private ModelRenderer _cachedRenderer;
	private ModelRenderer WheelRenderer => _cachedRenderer ??= Components.Get<ModelRenderer>( FindMode.EverythingInSelfAndDescendants );

	private void UpdateVisuals()
	{
		WorldRotation = TransformRotationSteer.RotateAroundAxis( Vector3.Right, -RollAngle );
		LocalPosition = StartPos + Vector3.Down * LastLength.MeterToInch() + Vector3.Down * LengthOffset;

		if ( WheelRenderer.IsValid() )
		{
			WheelRenderer.Attributes.Set( "Heat", BrakeTemperature );
			WheelRenderer.SceneObject?.Batchable = false;
		}
	}

	private struct WheelTraceData
	{
		internal Vector3 ContactNormal;
		internal Vector3 ContactPosition;
		internal float Compression;
		internal float Force;
		internal Surface Surface;
	}
	public void UpdateForce()
	{
		Vehicle.Body.ApplyForceAt( ContactPosition, FrictionForce + ContactNormal * Fz.MeterToInch() );
		FrictionForce = 0;
	}

	internal void StepPhys( VeloXBase vehicle, in float dt )
	{

		const int numSamples = 3;
		float halfWidth = Width.MeterToInch() * 0.5f;

		int hitCount = 0;
		WheelTraceData wheelTraceData = new();


		for ( int i = 0; i < numSamples; i++ )
		{
			float t = (float)i / (numSamples - 1);
			float offset = MathX.Lerp( -halfWidth, halfWidth, t );
			Vector3 start = vehicle.WorldTransform.PointToWorld( StartPos + Vector3.Right * offset + Vector3.Down * LengthOffset );
			Vector3 end = start + vehicle.WorldRotation.Down * RestLength.MeterToInch();
			if ( TraceWheel( vehicle, ref wheelTraceData, start, end, Width.MeterToInch() / numSamples, dt ) )
				hitCount++;
		}

		if ( hitCount > 0 )
		{

			IsOnGround = true;

			Fz = Math.Max( wheelTraceData.Force / hitCount, 0 );
			_compression = wheelTraceData.Compression / hitCount;
			ContactNormal = (wheelTraceData.ContactNormal / hitCount).Normal;
			ContactPosition = wheelTraceData.ContactPosition / hitCount;
			ContactSurface = wheelTraceData.Surface;
			LastLength = RestLength - _compression;

			UpdateHitVariables();
			UpdateFriction( dt );
		}
		else
		{
			IsOnGround = false;
			_compression = 0f;
			Fz = 0f;
			ContactNormal = Vector3.Up;
			ContactPosition = WorldPosition;
			LastLength = RestLength;

			UpdateHitVariables();
			UpdateFriction( dt );
		}

	}


	private bool TraceWheel( VeloXBase vehicle, ref WheelTraceData wheelTraceData, Vector3 start, Vector3 end, float width, in float dt )
	{
		SceneTraceResult trace;
		trace = Scene.Trace
					   .FromTo( start, end )
					   .Cylinder( width, Radius.MeterToInch() )
					   .Rotated( TransformRotationSteer * CylinderOffset )
					   .UseHitPosition( false )
					   .IgnoreGameObjectHierarchy( Vehicle.GameObject )
					   .WithCollisionRules( Vehicle.GameObject.Tags )
					   .Run();

		if ( trace.StartedSolid )
		{
			trace = Scene.Trace
							.FromTo( start, end + Vehicle.WorldRotation.Down * Radius.MeterToInch() )
							.UseHitPosition( false )
							.IgnoreGameObjectHierarchy( Vehicle.GameObject )
							.WithCollisionRules( Vehicle.GameObject.Tags )
							.Run();
			trace.EndPosition += Vehicle.WorldRotation.Up * Math.Min( Radius.MeterToInch(), trace.Distance );
		}

		//DebugOverlay.Trace( trace, overlay: true );
		if ( trace.Hit )
		{

			Vector3 contactPos = trace.EndPosition;
			Vector3 contactNormal = trace.Normal;
			Vector3 suspDir = (end - start);
			float suspDirLen = suspDir.Length;
			float currentLength = suspDirLen > 0
				? Math.Max( 0, Vector3.Dot( contactPos - start, suspDir / suspDirLen ) ).InchToMeter()
				: trace.Distance.InchToMeter();
			float compression = Math.Clamp( RestLength - currentLength, 0, RestLength );

			// Nonlinear spring
			float springForce = (SpringStiffness * StiffnessOffset) * compression * (1f + 2f * compression / RestLength);

			// Bump stop — progressive resistance near max compression
			float compressionRatio = compression / RestLength;

			// Damping
			float damperVelocity = (LastLength - currentLength) / dt;
			float damperForce = damperVelocity > 0 ? damperVelocity * ReboundStiffness : damperVelocity * CompressionStiffness;

			// Extra damping near compression limit
			if ( compressionRatio > 0.85f && damperVelocity > 0 )
			{
				float t = (compressionRatio - 0.85f) / 0.15f;
				damperForce += damperVelocity * CompressionStiffness * t * 2f;
			}

			float FzPoint = springForce + damperForce;

			wheelTraceData.ContactNormal += contactNormal;
			wheelTraceData.Surface = trace.Surface;
			wheelTraceData.ContactPosition += contactPos;
			wheelTraceData.Compression += compression;
			wheelTraceData.Force += Math.Max( 0, FzPoint );

			return true;
		}

		return false;
	}


	public void DoPhysics( in float dt )
	{
		if ( AutoSimulate )
			StepPhys( Vehicle, dt );
		StepRotation( Vehicle, dt );
	}

	private void StepRotation( VeloXBase vehicle, in float dt )
	{
		RollAngle += MathX.RadianToDegree( AngularVelocity ) * dt;
		RollAngle = (RollAngle % 360f + 360f) % 360f;
	}

	protected override void OnFixedUpdate()
	{

		UpdateSmoke();
	}
	protected override void OnUpdate()
	{
		UpdateVisuals();
		UpdateSkid();
	}
}
