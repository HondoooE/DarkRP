using System;

namespace VeloX;

/// <summary>
/// Aerodynamics for the motorcycle: longitudinal and lateral drag
/// proportional to v² using configurable drag coefficients.
/// </summary>
public partial class VeloXMotorcycle
{
	public const float RHO = 1.225f;

	[Property, Feature( "Aerodynamics" )] public float FrontalCd { get; set; } = 0.6f;
	[Property, Feature( "Aerodynamics" )] public float SideCd { get; set; } = 1.2f;

	private void SimulateAerodynamics( float dt )
	{
		if ( TotalSpeed < 1f )
			return;

		float frontalArea = Dimensions.x * Dimensions.z;
		float sideArea = Dimensions.y * Dimensions.z;
		float forwardSpeed = LocalVelocity.x.InchToMeter();
		float sideSpeed = LocalVelocity.y.InchToMeter();

		float longDrag = 0.5f * RHO * frontalArea * FrontalCd * forwardSpeed * Math.Abs( forwardSpeed ) * -1f;
		float latDrag = 0.5f * RHO * sideArea * SideCd * sideSpeed * Math.Abs( sideSpeed ) * -1f;

		var force = new Vector3( longDrag.MeterToInch(), latDrag.MeterToInch(), 0 )
			.RotateAround( Vector3.Zero, WorldRotation );

		Body.ApplyForce( force );
	}
}
