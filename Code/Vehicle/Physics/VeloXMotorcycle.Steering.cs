using System;

namespace VeloX;

/// <summary>
/// Handlebar steering for the motorcycle.
/// At low speed the rider steers directly via the handlebars.
/// At high speed the front wheel aligns with the lean angle —
/// counter-steer physics are handled implicitly by the lean system.
/// </summary>
public partial class VeloXMotorcycle
{
	[Property, Feature( "Steer" )] public float MaxSteerAngle { get; set; } = 35f;
	[Property, Feature( "Steer" )] public override float Caster { get; set; } = 30f;
	[Property, Feature( "Steer" )] public float SteerInputResponse { get; set; } = 5f;
	[Property, Feature( "Steer" )] public float SteerInputBlend { get; set; } = 3300f;

	private float currentSteerAngle;

	private void UpdateSteering( float dt )
	{
		// Blend between direct steer (low speed) and lean-induced steer (high speed)
		float speedBlend = Math.Clamp( TotalSpeed / SteerInputBlend, 0f, 1f );

		// Low speed: direct handlebar steering
		float directSteer = SteeringAngle * MaxSteerAngle * (1f - speedBlend);

		// High speed: front wheel follows target lean angle (reduced ratio)
		// Using targetLeanAngle instead of CurrentLeanAngle so the wheel
		// responds to rider input immediately, not after the body leans.
		float leanSteer = -targetLeanAngle * 0.3f * speedBlend;

		// Speed-dependent max angle reduction
		float speedReduction = 1f - Math.Clamp( TotalSpeed / 2000f, 0f, 0.7f );
		float targetAngle = (directSteer + leanSteer) * speedReduction;

		// Smooth interpolation via exponential decay
		currentSteerAngle = ExpDecay( currentSteerAngle, targetAngle, SteerInputResponse, dt );

		SteerAngle = new( 0, Math.Clamp( currentSteerAngle, -MaxSteerAngle, MaxSteerAngle ), 0 );
	}
}
