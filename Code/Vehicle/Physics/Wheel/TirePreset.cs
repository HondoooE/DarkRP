using Sandbox;
using System;

namespace VeloX;

/// <summary>
/// Pacejka "Magic Formula" tyre preset stored as a <see cref="GameResource"/>.
/// The formula <c>D * sin(C * atan(B*x - E*(B*x - atan(B*x))))</c>
/// maps normalised slip to a friction coefficient.
/// B = stiffness, C = shape, D = peak, E = curvature.
/// Longitudinal and lateral curves are configured separately so that
/// braking/traction behaviour can be tuned independently from cornering.
/// </summary>
[AssetType( Name = "Wheel Friction", Extension = "tire", Category = "VeloX" )]
public class TirePreset : GameResource
{
	public static TirePreset Default { get; } = ResourceLibrary.Get<TirePreset>( "frictions/default.tire" );

	// Longitudinal (traction / braking) Pacejka coefficients.
	public float LongitudinalB { get; set; } = 12f;
	public float LongitudinalC { get; set; } = 1.9f;
	public float LongitudinalD { get; set; } = 0.95f;
	public float LongitudinalE { get; set; } = 0.97f;

	// Lateral (cornering) Pacejka coefficients.
	public float LateralB { get; set; } = 11f;
	public float LateralC { get; set; } = 2.0f;
	public float LateralD { get; set; } = 0.92f;
	public float LateralE { get; set; } = 0.97f;

	private float peakLongitudinalSlip = -1;
	private float peakLateralSlip = -1;

	public float GetPeakLongitudinalSlip()
	{
		if ( peakLongitudinalSlip < 0 )
			peakLongitudinalSlip = CalcPeakSlip( EvaluateLongitudinal );
		return peakLongitudinalSlip;
	}

	public float GetPeakLateralSlip()
	{
		if ( peakLateralSlip < 0 )
			peakLateralSlip = CalcPeakSlip( EvaluateLateral );
		return peakLateralSlip;
	}

	public float EvaluateLongitudinal( float t ) => Pacejka( t, LongitudinalB, LongitudinalC, LongitudinalD, LongitudinalE );
	public float EvaluateLateral( float t ) => Pacejka( t, LateralB, LateralC, LateralD, LateralE );

	private static float Pacejka( float t, float B, float C, float D, float E )
		=> D * MathF.Sin( C * MathF.Atan( B * t - E * (B * t - MathF.Atan( B * t )) ) );

	private static float CalcPeakSlip( Func<float, float> eval )
	{
		float peak = 0;
		float yMax = 0;
		for ( float i = 0; i < 1f; i += 0.01f )
		{
			float y = eval( i );
			if ( y > yMax )
			{
				yMax = y;
				peak = i;
			}
		}
		return peak;
	}
}
