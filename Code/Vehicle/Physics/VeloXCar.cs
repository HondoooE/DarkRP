namespace VeloX;

/// <summary>
/// Concrete car implementation built on top of <see cref="VeloXBase"/>.
/// Adds driving aids (ABS, ESC, TCS), aerodynamics, anti-roll bars,
/// steering assist, drift detection, and an auto-unflip system.
/// Each subsystem lives in its own partial file for maintainability.
/// </summary>
[Group( "VeloX" )]
[Title( "VeloX - Car" )]
public partial class VeloXCar : VeloXBase
{
	protected override void OnFixedUpdate()
	{
		base.OnFixedUpdate();
		if ( IsProxy || !Body.IsValid() )
			return;

		Wheels ??= FindWheels();

		var dt = Time.Delta;
		SimulateAerodinamics( dt );
		UpdateAntiRollBar();
		UpdateSteering( dt );
		UpdateUnflip( dt );
		UpdateDrift( dt );

		Body.EnhancedCcd = ForwardSpeed > 500;

	}

	private void UpdateUnflip( float dt )
	{
		if ( Math.Abs( SteeringAngle ) < 0.1f )
			return;

		if ( IsOnGround || Math.Abs( WorldRotation.Roll() ) < 60 )
			return;

		var angVel = Body.WorldTransform.PointToLocal( WorldPosition + Body.AngularVelocity );


		float maxAngularVelocity = 2.0f;

		float velocityFactor = 1.0f - Math.Clamp( Math.Abs( angVel.x ) / maxAngularVelocity, 0f, 1f );

		if ( velocityFactor <= 0.01f )
			return;

		var force = SteeringAngle * velocityFactor * 150;

		Body.AngularVelocity -= Body.WorldRotation.Forward * force * dt;
	}
}
