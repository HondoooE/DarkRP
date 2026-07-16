namespace VeloX;

/// <summary>
/// Concrete motorcycle implementation built on top of <see cref="VeloXBase"/>.
/// Adds lean-based steering, gyroscopic stabilization, and aerodynamics.
/// Each subsystem lives in its own partial file for maintainability.
/// </summary>
[Group( "VeloX" )]
[Title( "VeloX - Motorcycle" )]
public partial class VeloXMotorcycle : VeloXBase
{
	public static float ExpDecay( float a, float b, float decay, float dt ) => b + (a - b) * MathF.Exp( -decay * dt );

	protected override void OnStart()
	{
		base.OnStart();
		InitSwingArm();
	}

	protected override void OnUpdate()
	{
		UpdateSwingArm();
	}

	protected override void OnFixedUpdate()
	{
		base.OnFixedUpdate();
		if ( IsProxy )
			return;

		var dt = Time.Delta;
		UpdateLean( dt );
		UpdateSteering( dt );
		SimulateAerodynamics( dt );

		Body.EnhancedCcd = ForwardSpeed > 500;
	}
}
