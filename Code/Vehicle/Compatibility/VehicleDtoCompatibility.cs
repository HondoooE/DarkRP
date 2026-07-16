using Sandbox.Driving;
using VeloX;

namespace Sandbox.Database.Dto
{
	public enum FuelType
	{
		Regular87,
		Regular92,
		Premium95,
		Premium98,
		Racing100
	}

	public enum CoverType
	{
		Default,
		Standart,
		Enhanced,
		DirtShield
	}

	public enum TuningType
	{
		Engine,
		Turbo,
		Aero,
		Brakes
	}

	public enum TireType
	{
		Default,
		Sport,
		Performance,
		Drift,
		Comfort,
		OffRoad,
		AllTerrain,
		Economy,
		SemiSlick,
		Slick,
		Track,
		Drag
	}

	public sealed class StickerDto
	{
		public int Layer { get; set; }
	}

	public sealed class VehicleDto
	{
		public Guid Id { get; set; }
		public string PrefabPath { get; set; }
		public CarLicense License { get; set; }
		public Dictionary<TuningType, int> TuningLevels { get; set; } = [];
		public TireType EquippedTire { get; set; }
		public List<float> ForwardGearRatios { get; set; }
		public List<float> ReverseGearRatios { get; set; }
		public float? FinalGearRatio { get; set; }
		public List<StickerDto> Stickers { get; set; } = [];
		public FuelType CurrentFuelType { get; set; } = FuelType.Regular92;
		public float CurrentFuel { get; set; } = -1f;
		public float DirtAmount { get; set; }
		public CoverType CurrentCoverType { get; set; }
		public float SuspensionLength { get; set; }
		public float SuspensionStiffness { get; set; } = 1f;
		public float Mass { get; set; } = 1f;
		public float MassCenterX { get; set; }
		public float MassCenterZ { get; set; }
		public float GripOffset { get; set; }
		public float SuspensionOffset { get; set; }
		public float TurboBoost { get; set; }
		public float MaxSteerAngle { get; set; }
		public EngineResource EngineResource { get; set; }
		public TransmissionResource TransmissionResource { get; set; }
		public DifferentialResource DifferentialResource { get; set; }
	}
}
