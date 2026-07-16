using Sandbox;
using System;
using System.Text.Json.Serialization;
using System.Threading;

namespace VeloX;

/// <summary>
/// Tyre friction model. Computes longitudinal and lateral forces from
/// slip ratios (sx, sy) using a curve-based approach (Pacejka evaluate).
/// Key features:
///   - Load-sensitive grip (grip falls off at high Fz)
///   - Combined slip friction circle (fx/fy scaled by slip-vector normal)
///   - Low-speed corrective force to prevent creep when stationary
///   - Camber-dependent lateral grip
/// Runs once per wheel per physics step.
/// </summary>
public partial class VeloXWheel
{
	/// <summary>
	/// Constant torque acting similar to brake torque.
	/// Imitates rolling resistance.
	/// </summary>
	[Property, Range( 0, 500 ), Sync] public float RollingResistanceTorque { get; set; } = 30f;

	/// <summary>
	/// Maximum load the tire is rated for in [N]. 
	/// Used to calculate friction.Default value is adequate for most cars but
	/// larger and heavier vehicles such as semi trucks will use higher values.
	/// A good rule of the thumb is that this value should be 2x the Load
	/// while vehicle is stationary.
	/// </summary>
	[Property, Sync] public float LoadRating { get; set; } = 5400;


	/// <summary>
	/// The amount of torque returned by the wheel.
	/// Under no-slip conditions this will be equal to the torque that was input.
	/// When there is wheel spin, the value will be less than the input torque.
	/// </summary>
	public float CounterTorque { get; private set; }

	private const float relax = 0.006f;

	//[Property, Range( 0, 2 )] public float BrakeMult { get; set; } = 1f;
	public Vector3 FrictionForce;


	private Vector3 hitContactVelocity;
	private Vector3 hitForwardDirection;
	private Vector3 hitSidewaysDirection;
	private float lngSlip;
	private float latSlip;

	public Vector3 ContactRight => hitSidewaysDirection;
	public Vector3 ContactForward => hitForwardDirection;

	public float LongitudinalSlip => sx;
	public float LongitudinalSpeed => vx;
	public bool IsSkiddingLongitudinally => NormalizedLongitudinalSlip > 0.35f;
	public float NormalizedLongitudinalSlip => Math.Clamp( Math.Abs( LongitudinalSlip ), 0, 1 );

	public float LateralSlip => sy;
	public float LateralSpeed => vy;
	public bool IsSkiddingLaterally => NormalizedLateralSlip > 0.35f;
	public float NormalizedLateralSlip => Math.Clamp( Math.Abs( LateralSlip ), 0, 1 );

	public bool IsSkidding => IsSkiddingLaterally || IsSkiddingLongitudinally;
	public float NormalizedSlip => (NormalizedLateralSlip + NormalizedLongitudinalSlip) / 2f;

	[Property, Group( "Traction" )] public float GripOffset { get; set; }
	[Property, Group( "Traction" )] public float LatMul { get; private set; } = 1;
	[Property, Group( "Traction" )] public float LngMul { get; private set; } = 1;
	private float LoadContribution = 0.25f;

	// speed
	[Sync, JsonIgnore, Property, Group( "Debug" )] private float vx { get; set; }
	[Sync, JsonIgnore, Property, Group( "Debug" )] private float vy { get; set; }

	// force
	[Sync, JsonIgnore, Property, Group( "Debug" )] private float fx { get; set; }
	[Sync, JsonIgnore, Property, Group( "Debug" )] private float fy { get; set; }

	// slip
	[Sync, JsonIgnore, Property, Group( "Debug" )] private float sx { get; set; }
	[Sync, JsonIgnore, Property, Group( "Debug" )] private float sy { get; set; }

	private Vector3 lowSpeedReferencePosition;
	private bool lowSpeedReferenceIsSet;
	private Vector3 currentPosition;
	private Vector3 referenceError;
	private Vector3 correctiveForce;
	public bool wheelIsBlocked;

	private void UpdateHitVariables()
	{
		if ( IsOnGround )
		{
			hitContactVelocity = Vehicle.Body.GetVelocityAtPoint( ContactPosition );

			hitForwardDirection = ContactNormal.Cross( TransformRotationSteer.Right ).Normal;
			hitSidewaysDirection = Rotation.FromAxis( ContactNormal, 90f ) * hitForwardDirection;

			vx = hitContactVelocity.Dot( hitForwardDirection ).InchToMeter();
			vy = hitContactVelocity.Dot( hitSidewaysDirection ).InchToMeter();

		}
		else
		{
			vx = 0;
			vy = 0;
		}
	}
	/// <summary>
	/// Main friction solve. Called each physics tick after suspension forces
	/// are resolved. Works in metric space internally, outputs forces in
	/// engine-native units via <see cref="FrictionForce"/>.
	/// </summary>
	private void UpdateFriction( float dt )
	{
		var motorTorque = DriveTorque;
		var brakeTorque = BrakeTorque;

		float allWheelLoadSum = Vehicle.CombinedLoad;

		LoadContribution = allWheelLoadSum == 0 ? 1f : Fz / allWheelLoadSum;

		float mRadius = Radius;

		float invDt = 1f / dt;
		float invRadius = 1f / mRadius;
		float inertia = Inertia;
		float invInertia = 1f / Inertia;

		// --- Load sensitivity ---
		// Real tyres lose grip-per-newton as vertical load increases.
		// We approximate this with an exponential saturation curve.
		float loadClamped = Math.Clamp( Fz, 0, LoadRating );
		float loadPercent = Math.Clamp( Fz / LoadRating, 0f, 1f );
		float loadSensitivity = 1f + (1f - loadPercent) * 0.5f;
		float gripBase = (1 + GripOffset) * SurfaceGrip * loadSensitivity;
		float forwardLoadFactor = loadClamped * 1.35f * gripBase;
		float sideLoadFactor = loadClamped * 1.9f * gripBase;


		float slipLoadModifier = 1f - loadPercent * 0.4f;

		float mass = Vehicle.Body.Mass;
		float absForwardSpeed = Math.Abs( vx );
		float forwardForceClamp = mass * LoadContribution * absForwardSpeed * invDt;
		float absSideSpeed = Math.Abs( vy );
		float sideForceClamp = mass * LoadContribution * absSideSpeed * invDt;

		float forwardSpeedClamp = 1.5f * (dt / 0.005f);
		forwardSpeedClamp = Math.Clamp( forwardSpeedClamp, 1.5f, 10f );
		float clampedAbsForwardSpeed = Math.Max( absForwardSpeed, forwardSpeedClamp );

		float peakForwardFrictionForce = 11000 * (1 - MathF.Exp( -0.00014f * forwardLoadFactor ));
		float absCombinedBrakeTorque = Math.Max( 0, brakeTorque + RollingResistanceTorque );

		// Brake sign: use vx when moving, angular velocity when slow, zero when truly stopped
		float brakeSignSource = absForwardSpeed > 0.05f ? vx : AngularVelocity * mRadius;
		float brakeSign = Math.Abs( brakeSignSource ) > 0.01f ? (brakeSignSource > 0 ? -1f : 1f) : 0f;
		float signedCombinedBrakeTorque = absCombinedBrakeTorque * brakeSign;
		float signedCombinedBrakeForce = signedCombinedBrakeTorque * invRadius;
		float motorForce = motorTorque * invRadius;

		// Static brake reaction: when the wheel is essentially stopped, the brake/handbrake
		// must act as a static reaction against engine creep torque (idle torque coming
		// through the clutch). Without this, brakeSign is 0 at standstill and motorForce
		// passes straight through to the chassis, causing the car to slowly creep forward
		// even when the player provides no input.
		if ( brakeSign == 0f && absCombinedBrakeTorque > 0f )
		{
			float maxStaticBrakeForce = absCombinedBrakeTorque * invRadius;
			signedCombinedBrakeForce = Math.Clamp( -motorForce, -maxStaticBrakeForce, maxStaticBrakeForce );
		}

		float forwardInputForce = motorForce + signedCombinedBrakeForce;
		float absMotorTorque = Math.Abs( motorTorque );
		float absBrakeTorque = Math.Abs( brakeTorque );

		float maxForwardForce = Math.Min( peakForwardFrictionForce, forwardForceClamp );

		maxForwardForce = absMotorTorque < absBrakeTorque ? maxForwardForce : peakForwardFrictionForce;
		fx = forwardInputForce > maxForwardForce ? maxForwardForce
			: forwardInputForce < -maxForwardForce ? -maxForwardForce : forwardInputForce;


		wheelIsBlocked = false;
		if ( IsOnGround )
		{
			float combinedWheelForce = motorForce + absCombinedBrakeTorque * invRadius * -Math.Sign( AngularVelocity );
			float wheelForceClampOverflow = 0;
			if ( (combinedWheelForce >= 0 && AngularVelocity < 0) || (combinedWheelForce < 0 && AngularVelocity > 0) )
			{
				float absWheelForceClamp = Math.Abs( AngularVelocity ) * inertia * invRadius * invDt;
				float absCombinedWheelForce = combinedWheelForce < 0 ? -combinedWheelForce : combinedWheelForce;
				float wheelForceDiff = absCombinedWheelForce - absWheelForceClamp;
				wheelForceClampOverflow = Math.Max( 0, wheelForceDiff ) * Math.Sign( combinedWheelForce );
				combinedWheelForce = Math.Clamp( combinedWheelForce, -absWheelForceClamp, absWheelForceClamp );
			}
			AngularVelocity += combinedWheelForce * mRadius * invInertia * dt;

			// Surface (corrective) force
			float noSlipAngularVelocity = vx * invRadius;
			float angularVelocityError = AngularVelocity - noSlipAngularVelocity;

			float angularVelocityCorrectionForce = Math.Clamp( -angularVelocityError * inertia * invRadius * invDt, -maxForwardForce, maxForwardForce );
			if ( absMotorTorque < absBrakeTorque && Math.Abs( wheelForceClampOverflow ) > Math.Abs( angularVelocityCorrectionForce ) )
			{
				wheelIsBlocked = true;
				AngularVelocity += vx > 0 ? 1e-10f : -1e-10f;
			}
			else
			{
				AngularVelocity += angularVelocityCorrectionForce * mRadius * invInertia * dt;
			}
		}
		else
		{
			float maxBrakeTorque = AngularVelocity * inertia * invDt + motorTorque;
			maxBrakeTorque = maxBrakeTorque < 0 ? -maxBrakeTorque : maxBrakeTorque;
			float brakeTorqueSign = AngularVelocity < 0f ? -1f : 1f;
			float clampedBrakeTorque = Math.Clamp( absCombinedBrakeTorque, -maxBrakeTorque, maxBrakeTorque );
			AngularVelocity += (motorTorque - brakeTorqueSign * clampedBrakeTorque) * invInertia * dt;
		}

		float absAngularVelocity = AngularVelocity < 0 ? -AngularVelocity : AngularVelocity;
		float maxCounterTorque = inertia * absAngularVelocity;
		CounterTorque = Math.Clamp( (signedCombinedBrakeForce - fx) * mRadius, -maxCounterTorque, maxCounterTorque );

		sx = (vx - AngularVelocity * mRadius) / clampedAbsForwardSpeed;
		// sx *= slipLoadModifier;

		sy = CalcLatSlipRatio( vx, vy );
		// sy *= slipLoadModifier;

		float peakSideFrictionForce = 18000 * (1 - MathF.Exp( -0.0001f * sideLoadFactor ));

		float latCoeff = Math.Clamp( Math.Abs( vy ) / relax * dt, 0f, 1f );

		float latSlipTarget = Tire.EvaluateLateral( sy ) * -Math.Sign( vy ) * LatMul;
		latSlip += (latSlipTarget - latSlip) * latCoeff;

		fy = latSlip * sideLoadFactor;
		fy = Math.Clamp( fy, -sideForceClamp, sideForceClamp );



		// Calculate effect of camber on friction
		float camberFrictionCoeff = Math.Max( 0, Vehicle.WorldRotation.Up.Dot( ContactNormal ) );
		fy *= camberFrictionCoeff;

		if ( IsOnGround && absForwardSpeed < 0.12f && absSideSpeed < 0.12f )
		{
			float verticalOffset = RestLength + mRadius;
			var transformPosition = WorldPosition;

			var transformUp = TransformRotationSteer.Up;

			currentPosition.x = transformPosition.x - transformUp.x * verticalOffset;
			currentPosition.y = transformPosition.y - transformUp.y * verticalOffset;
			currentPosition.z = transformPosition.z - transformUp.z * verticalOffset;

			if ( !lowSpeedReferenceIsSet )
			{
				lowSpeedReferenceIsSet = true;
				lowSpeedReferencePosition = currentPosition;
			}
			else
			{
				referenceError.x = lowSpeedReferencePosition.x - currentPosition.x;
				referenceError.y = lowSpeedReferencePosition.y - currentPosition.y;
				referenceError.z = lowSpeedReferencePosition.z - currentPosition.z;

				// PD controller: proportional + derivative damping to prevent oscillation
				float corrGain = 0.5f * invDt * LoadContribution * mass;
				float dampGain = 0.8f * LoadContribution * mass;
				correctiveForce.x = corrGain * referenceError.x - dampGain * hitContactVelocity.x.InchToMeter();
				correctiveForce.y = corrGain * referenceError.y - dampGain * hitContactVelocity.y.InchToMeter();
				correctiveForce.z = corrGain * referenceError.z - dampGain * hitContactVelocity.z.InchToMeter();

				if ( wheelIsBlocked && absAngularVelocity < 0.5f )
				{
					fx += correctiveForce.Dot( hitForwardDirection );
				}
				fy += correctiveForce.Dot( hitSidewaysDirection );
			}
		}
		else
		{
			lowSpeedReferenceIsSet = false;
		}

		if ( absForwardSpeed > 0.01f || absAngularVelocity > 0.01f )
			fy *= Math.Abs( new Vector2( sx, sy ).Normal.y );

		fx = Math.Clamp( fx, -peakForwardFrictionForce, peakForwardFrictionForce );
		fy = Math.Clamp( fy, -peakSideFrictionForce, peakSideFrictionForce );

		// High-slip braking correction: when braking causes the longitudinal
		// slip to exceed 0.8 (wheel nearly locked or spinning backwards),
		// gradually redirect the combined friction force to oppose the
		// contact-patch velocity.  Without this, the friction circle kills
		// lateral grip while the braking force still acts along the (steered)
		// wheel heading, creating a wrong-direction lateral push.
		float absSlipX = Math.Abs( sx );
		if ( IsOnGround && absSlipX > 0.8f && sx * vx >= 0f )
		{
			float contactSpeed = MathF.Sqrt( vx * vx + vy * vy );
			if ( contactSpeed > 0.01f )
			{
				float totalFriction = MathF.Sqrt( fx * fx + fy * fy );
				float blend = Math.Clamp( (absSlipX - 0.8f) * 5f, 0f, 1f );

				float invSpeed = 1f / contactSpeed;
				float velFx = -vx * invSpeed * totalFriction;
				float velFy = -vy * invSpeed * totalFriction;

				fx += (velFx - fx) * blend;
				fy += (velFy - fy) * blend;
			}
		}

		if ( IsOnGround )
		{
			FrictionForce += hitSidewaysDirection * fy.MeterToInch();
			FrictionForce += hitForwardDirection * fx.MeterToInch();
		}
		else
			FrictionForce = Vector3.Zero;
	}

	private static float CalcLatSlipRatio( float vLong, float vLat )
	{
		// atan2 only sees the *angle* between (vLong, vLat), not the magnitude — so a
		// stationary car with sub-cm/s physics jitter (e.g. vx=0.001, vy=0.005) yields
		// a slip angle of ~0.87, which falsely triggers tire smoke and skid sound.
		// Require a real lateral speed before reporting any slip.
		if ( Math.Abs( vLat ) < 0.1f )
			return 0;

		float slipAngleRad = MathF.Atan2( Math.Abs( vLat ), Math.Abs( vLong ) );

		return Math.Clamp( slipAngleRad / (MathF.PI * 0.5f), 0, 1 );
	}



	[ConVar( "draw_friction_debug", ConVarFlags.Saved )]
	private static bool DrawFrictionDebug { get; set; } = false;

	protected override void OnPreRender()
	{
		if ( !DrawFrictionDebug )
			return;
		Gizmo.Transform = WorldTransform.WithRotation( TransformRotationSteer.RotateAroundAxis( Vector3.Right, 90 ) );
		Gizmo.Draw.IgnoreDepth = true;
		Gizmo.Draw.LineCircle( 0, Radius.MeterToInch() );
		var lat = Vector3.Left * fy * 0.00015f * Radius.MeterToInch();
		var lon = Vector3.Down * fx * 0.00015f * Radius.MeterToInch();
		Gizmo.Draw.Line( 0, lat );
		Gizmo.Draw.Line( 0, lon );
		Gizmo.Draw.SolidSphere( lon + lat, 1 );
	}
}




//float wI = AngularVelocity;

//float linearVel = AngularVelocity * Radius;
//float vDelta = linearVel - vx;

//float contactLngVelAbs = Math.Abs( vx );

//float lngSlipDenominator = Math.Max( contactLngVelAbs, 1f );

//sx = contactLngVelAbs == 0f ? 0f : vDelta / lngSlipDenominator;

//sy = CalcLatSlipRatio( vx, vy );

//float slipUsage = MathF.Sqrt( sx * sx + sy * sy );

//if ( slipUsage > 1f )
//{
//	sx /= slipUsage;
//	sy /= slipUsage;
//}

//float maxTorque = Tire.EvaluateLongitudinal( MathF.Abs( sx ) ) * Fz * mRadius;
//float errorTorque = (AngularVelocity - vx / mRadius) * inertia / dt;

//float surfaceTorque = Math.Clamp( errorTorque, -maxTorque, maxTorque );
//AngularVelocity -= surfaceTorque / inertia * dt;

//AngularVelocity += motorTorque / inertia * dt;
//float tb = brakeTorque * (AngularVelocity > 0 ? -1 : 1);
//float tbCap = MathF.Abs( AngularVelocity ) * inertia / dt;
//float Tbr = MathF.Abs( tb ) - MathF.Abs( tbCap );
//Tbr = MathF.Max( Tbr, 0 );
//tb = Math.Clamp( tb, -tbCap, tbCap );
//AngularVelocity += tb / inertia * dt;



//Tbr *= (AngularVelocity > 0 ? -1 : 1);
//float TbCap2 = Math.Abs( AngularVelocity ) * inertia / dt;
//float Tb2 = Math.Clamp( Tbr, -TbCap2, TbCap2 );
//AngularVelocity += Tb2 / inertia * dt;

//float deltaOmegaTorque = (AngularVelocity - wI) * inertia / dt;
//CounterTorque = -surfaceTorque + tb + Tb2 - deltaOmegaTorque;

//float lngSlipTarget = Tire.EvaluateLongitudinal( Math.Abs( sx ) ) * Math.Sign( sx ) * LngMul;

//float lngCoeff = Math.Clamp( Math.Abs( vDelta ) / relax * dt, 0f, 1f );
//lngSlip += (lngSlipTarget - lngSlip) * lngCoeff;


//float latSlipTarget = Tire.EvaluateLateral( sy ) * -Math.Sign( vy ) * LatMul;

//float latCoeff = Math.Clamp( Math.Abs( vy ) / relax * dt, 0f, 1f );
//latSlip += (latSlipTarget - latSlip) * latCoeff;


//fx = lngSlip * Fz;
//fy = latSlip * Fz;


//// Calculate effect of camber on friction
//float camberFrictionCoeff = Math.Max( 0, Vehicle.WorldRotation.Up.Dot( ContactNormal ) );
//fy *= camberFrictionCoeff;

//if ( IsOnGround )
//{
//	FrictionForce += hitSidewaysDirection * fy.MeterToInch();
//	FrictionForce += hitForwardDirection * fx.MeterToInch();
//}
//else
//	FrictionForce = Vector3.Zero;
