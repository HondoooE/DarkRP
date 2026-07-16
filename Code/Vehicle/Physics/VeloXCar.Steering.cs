using VeloX.Utils;

namespace VeloX;

/// <summary>
/// Steering assist: blends the player's raw input with an automatic
/// counter-steer force derived from the vehicle's velocity angle and
/// yaw rate. At higher speeds the maximum wheel angle is reduced,
/// and the assist nudges the front wheels towards the direction of
/// travel — similar to what GTA V does under the hood.
/// </summary>
public partial class VeloXCar
{
	public static float ExpDecay( float a, float b, float decay, float dt ) => b + (a - b) * MathF.Exp( -decay * dt );
	[Property, Feature( "Steer" )] public float MaxSteerAngle { get; set; } = 40f;
	[Property, Feature( "Steer" )] public float SteerAngleOffset { get; set; }
	[Property, Feature( "Steer" )] public override float Caster { get; set; } = 25;

	public static float SteerReturnSpeed { get; set; } = 6f;
	public static float SteerInputResponse { get; set; } = 3f;


	[ConVar( "assist_mult" )]
	public static float MaxSteerAngleMultiplier { get; set; } = 1f;

	public static float CounterSteerStrength { get; set; } = 0.6f;
	public int CarDirection { get { return ForwardSpeed < 1 ? 0 : (VelocityAngle < 90 && VelocityAngle > -90 ? 1 : -1); } }
	public float VelocityAngle { get; private set; }


	private float currentSteerAngle;
	private float smoothedTargetAngle;
	private void UpdateSteering( float dt )
	{
		var maxsteer = SteerAngleOffset + MaxSteerAngle;
		float targetSteerAngle = SteeringAngle * maxsteer;
		float absSpeed = Math.Abs( ForwardSpeed );
		if ( !FullSteer )
			targetSteerAngle *= Math.Clamp( 1 - Math.Clamp( absSpeed / 5000, 0f, 0.85f ), -1, 1 );

		VelocityAngle = -Body.Velocity.SignedAngle( WorldRotation.Forward, WorldRotation.Up );

		float targetAngle = 0;

		if ( CarDirection > 0 && IsOnGround )
		{
			// Assist fades in between 20 and 150
			float speedFactor = Math.Clamp( (absSpeed - 20f) / 130f, 0f, 1f );

			// At high speed tires produce more lateral force per degree,
			// so reduce assist gain progressively to prevent oscillation
			float gainFactor = 1f / (1f + absSpeed * 0.002f);

			// Dead zone: ignore sub-degree noise in velocity angle
			float angle = Math.Abs( VelocityAngle ) < 1f ? 0f : VelocityAngle;

			// Counter-steer: turn wheels toward the drift direction (GTA-style)
			float counterSteer = angle * CounterSteerStrength * speedFactor * gainFactor;

			// Yaw rate (derivative) damping: counteract correction while the car
			// is already rotating, preventing overshoot that causes wobble
			float yawRate = Body.AngularVelocity.Dot( WorldRotation.Up );

			targetAngle = counterSteer - yawRate * 5f * speedFactor * gainFactor;
		}

		smoothedTargetAngle = ExpDecay( smoothedTargetAngle, targetAngle, 8f, Time.Delta );

		float lerpSpeed = Math.Abs( SteeringAngle ) < 0.1f ? SteerReturnSpeed * 4 : SteerInputResponse;

		currentSteerAngle = ExpDecay( currentSteerAngle, targetSteerAngle, lerpSpeed, Time.Delta );
		SteerAngle = new( 0, Math.Clamp( currentSteerAngle + smoothedTargetAngle, -maxsteer, maxsteer ), 0 );
	}
}
