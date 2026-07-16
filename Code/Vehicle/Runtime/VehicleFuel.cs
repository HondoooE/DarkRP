namespace Sandbox.Driving;

public sealed class VehicleFuel : Component
{
	[Property, Sync( SyncFlags.FromHost )] public float CurrentFuel { get; set; } = 100f;
	[Property, Sync( SyncFlags.FromHost )] public float MaxFuel { get; set; } = 100f;
}
