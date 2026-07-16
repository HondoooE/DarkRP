namespace VeloX;

[AssetType( Name = "Differential", Extension = "diff", Category = "VeloX" )]
[Icon( "swap_horiz" )]
public sealed class DifferentialResource : GameResource
{
	[Property] public string Name { get; set; } = "Differential";

	/// <summary>
	///     Price of the differential.
	/// </summary>
	[Property] public int Price { get; set; }

	/// <summary>
	///     Shop category of the differential.
	/// </summary>
	[Property] public PartCategory Category { get; set; } = PartCategory.Standard;

	/// <summary>
	///     Differential type: Open, Locked, or LimitedSlip.
	/// </summary>
	[Property] public Differential.DifferentialType Type { get; set; } = Differential.DifferentialType.Open;

	/// <summary>
	///     Torque bias between left (A) and right (B) output. 0 = all to A, 1 = all to B.
	/// </summary>
	[Property, Range( 0, 1 )] public float BiasAB { get; set; } = 0.5f;

	/// <summary>
	///     Stiffness of locking differential. Higher = less speed difference between outputs.
	/// </summary>
	[Property, Range( 0, 1 )] public float Stiffness { get; set; } = 0.5f;

	/// <summary>
	///     Stiffness of LSD differential under acceleration.
	/// </summary>
	[Property, Range( 0, 1 )] public float PowerRamp { get; set; } = 1f;

	/// <summary>
	///     Stiffness of LSD differential under braking.
	/// </summary>
	[Property, Range( 0, 1 )] public float CoastRamp { get; set; } = 0.5f;

	/// <summary>
	///     Slip torque of limited slip differential.
	/// </summary>
	[Property] public float SlipTorque { get; set; } = 400f;

	/// <summary>
	///     Angular inertia of the differential.
	/// </summary>
	[Property, Range( 0.0002f, 2f )] public float Inertia { get; set; } = 0.05f;

	public static IReadOnlyList<DifferentialResource> All => ResourceLibrary.GetAll<DifferentialResource>().ToList();

	/// <summary>
	///     Applies this resource data to a Differential component.
	/// </summary>
	public void ApplyTo( Differential differential )
	{
		differential.Type = Type;
		differential.BiasAB = BiasAB;
		differential.Stiffness = Stiffness;
		differential.PowerRamp = PowerRamp;
		differential.CoastRamp = CoastRamp;
		differential.SlipTorque = SlipTorque;
		differential.Inertia = Inertia;
	}
}
