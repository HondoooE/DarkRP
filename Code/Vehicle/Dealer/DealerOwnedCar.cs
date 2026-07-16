public sealed class DealerOwnedCar : Component
{
	[Sync( SyncFlags.FromHost )]
	public string CarPath { get; set; }

	[Sync( SyncFlags.FromHost )]
	public string LicensePlate { get; set; }
}
