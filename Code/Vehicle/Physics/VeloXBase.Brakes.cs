namespace VeloX;

/// <summary>
/// Brake tuning multipliers for <see cref="VeloXBase"/>.
/// Per-wheel thermal state lives in <see cref="VeloXWheel"/>.
/// </summary>
public abstract partial class VeloXBase
{
	/// <summary>
	/// Multiplier applied to <see cref="BrakeForce"/>. Increased by the Brakes tuning level.
	/// Default 1.0 = stock brakes.
	/// </summary>
	public float BrakeForceMult { get; set; } = 1f;

	/// <summary>
	/// How much heat the brakes can absorb before fully fading.
	/// Higher = better cooling / bigger rotors.  Stock = 1.0.
	/// Each brake tuning level adds +0.20 (max 2.0 at lvl 5).
	/// </summary>
	public float BrakeHeatCapacity { get; set; } = 1f;

	/// <summary>Average brake temperature across all wheels (0–1).</summary>
	public float BrakeTemperature
	{
		get
		{
			if ( Wheels is not { Count: > 0 } ) return 0f;
			float sum = 0f;
			for ( int i = 0; i < Wheels.Count; i++ )
				sum += Wheels[i].BrakeTemperature;
			return sum / Wheels.Count;
		}
	}
}
