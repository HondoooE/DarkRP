using System.Collections.Generic;

namespace VeloX;

[AssetType( Name = "Transmission", Extension = "trans", Category = "VeloX" )]
[Icon( "settings" )]
public sealed class TransmissionResource : GameResource
{
	[Property] public string Name { get; set; } = "Transmission";

	/// <summary>
	///     Price of the transmission.
	/// </summary>
	[Property] public int Price { get; set; }

	/// <summary>
	///     Shop category of the transmission.
	/// </summary>
	[Property] public PartCategory Category { get; set; } = PartCategory.Standard;

	/// <summary>
	///     Transmission type: Manual or Automatic.
	/// </summary>
	[Property] public Transmission.TransmissionShiftType TransmissionType { get; set; } = Transmission.TransmissionShiftType.Automatic;

	/// <summary>
	///     Forward gear ratios starting from 1st gear.
	/// </summary>
	[Property, Group( "Gearing" )] public List<float> ForwardGears { get; set; } = [3.59f, 2.02f, 1.38f, 1f, 0.87f];

	/// <summary>
	///     Reverse gear ratios starting from 1st reverse gear.
	/// </summary>
	[Property, Group( "Gearing" )] public List<float> ReverseGears { get; set; } = [-4f];

	/// <summary>
	///     Final gear multiplier (axle/differential ratio).
	/// </summary>
	[Property, Group( "Gearing" )] public float FinalGearRatio { get; set; } = 4.3f;

	/// <summary>
	///     Is the automatic gearbox sequential?
	/// </summary>
	[Property, Group( "Shifting" )] public bool IsSequential { get; set; }

	/// <summary>
	///     Allow gear skipping on upshift.
	/// </summary>
	[Property, Group( "Shifting" )] public bool AllowUpshiftGearSkipping { get; set; }

	/// <summary>
	///     Allow gear skipping on downshift.
	/// </summary>
	[Property, Group( "Shifting" )] public bool AllowDownshiftGearSkipping { get; set; } = true;

	/// <summary>
	///     Time it takes to shift between gears.
	/// </summary>
	[Property, Group( "Shifting" )] public float ShiftDuration { get; set; } = 0.2f;

	/// <summary>
	///     Time after shifting during which shifting is disabled.
	/// </summary>
	[Property, Group( "Shifting" )] public float PostShiftBan { get; set; } = 0.5f;

	/// <summary>
	///     RPM at which automatic transmission shifts up.
	/// </summary>
	[Property, Group( "Shifting" )] public float UpshiftRPM { get; set; } = 2800;

	/// <summary>
	///     RPM at which automatic transmission shifts down.
	/// </summary>
	[Property, Group( "Shifting" )] public float DownshiftRPM { get; set; } = 1400;

	/// <summary>
	///     Enable variable shift point based on engine load.
	/// </summary>
	[Property, Group( "Shifting" )] public bool VariableShiftPoint { get; set; } = true;

	/// <summary>
	///     Intensity of variable shift point adjustment.
	/// </summary>
	[Property, Group( "Shifting" ), Range( 0, 1 )] public float VariableShiftIntensity { get; set; } = 0.3f;

	/// <summary>
	///     How much inclines affect shift point position.
	/// </summary>
	[Property, Group( "Shifting" ), Range( 0, 4 )] public float InclineEffectCoeff { get; set; }

	/// <summary>
	///     Behavior when switching between D/N/R gears.
	/// </summary>
	[Property, Group( "DNR" )] public Transmission.AutomaticTransmissionDNRShiftType DNRShiftType { get; set; } = Transmission.AutomaticTransmissionDNRShiftType.Auto;

	/// <summary>
	///     Speed threshold for D/N/R switching.
	/// </summary>
	[Property, Group( "DNR" )] public float DnrSpeedThreshold { get; set; } = 0.4f;

	/// <summary>
	///     Gear input must be held to stay in gear (H-shifter).
	/// </summary>
	[Property, Group( "Manual" )] public bool HoldToKeepInGear { get; set; }

	/// <summary>
	///     Clutch must be released below this value for shifts to occur.
	/// </summary>
	[Property, Group( "Manual" ), Range( 0, 1 )] public float ClutchInputShiftThreshold { get; set; } = 1f;

	/// <summary>
	///     Angular inertia of the transmission.
	/// </summary>
	[Property, Range( 0.0002f, 2f )] public float Inertia { get; set; } = 0.05f;

	public static IReadOnlyList<TransmissionResource> All => ResourceLibrary.GetAll<TransmissionResource>().ToList();

	/// <summary>
	///     Applies this resource data to a Transmission component.
	/// </summary>
	public void ApplyTo( Transmission transmission )
	{
		transmission.TransmissionType = TransmissionType;
		transmission.GearingProfile = new Transmission.TransmissionGearingProfile
		{
			ForwardGears = new List<float>( ForwardGears ),
			ReverseGears = new List<float>( ReverseGears ),
		};
		transmission.FinalGearRatio = FinalGearRatio;
		transmission.IsSequential = IsSequential;
		transmission.AllowUpshiftGearSkipping = AllowUpshiftGearSkipping;
		transmission.AllowDownshiftGearSkipping = AllowDownshiftGearSkipping;
		transmission.ShiftDuration = ShiftDuration;
		transmission.PostShiftBan = PostShiftBan;
		transmission.UpshiftRPM = UpshiftRPM;
		transmission.DownshiftRPM = DownshiftRPM;
		transmission.VariableShiftPoint = VariableShiftPoint;
		transmission.VariableShiftIntensity = VariableShiftIntensity;
		transmission.InclineEffectCoeff = InclineEffectCoeff;
		transmission.DNRShiftType = DNRShiftType;
		transmission.HoldToKeepInGear = HoldToKeepInGear;
		transmission.ClutchInputShiftThreshold = ClutchInputShiftThreshold;
		transmission.Inertia = Inertia;
		transmission.LoadGearsFromGearingProfile();
	}
}
