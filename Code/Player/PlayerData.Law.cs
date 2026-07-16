public sealed partial class PlayerData
{
	[Sync] public bool IsWanted { get; set; }
	[Sync] public string WantedReason { get; set; }
	[Sync] public bool IsArrested { get; set; }
	[Sync] public float ArrestTimeRemaining { get; set; }
	[Sync] public int PendingFineId { get; set; }
	[Sync] public int PendingFineAmount { get; set; }
	[Sync] public string PendingFineIssuerName { get; set; }
	[Sync] public Guid PendingFineIssuerId { get; set; }
	[Sync] public float PendingFineTimeRemaining { get; set; }

	void TickLawState()
	{
		TickPendingFine();

		if ( !IsArrested )
			return;

		ArrestTimeRemaining = Math.Max( 0.0f, ArrestTimeRemaining - Time.Delta );
		if ( ArrestTimeRemaining > 0.0f )
			return;

		var player = Player.For( PlayerId );
		player?.ReleaseFromArrest();
	}

	void TickPendingFine()
	{
		if ( PendingFineId <= 0 )
			return;

		PendingFineTimeRemaining = Math.Max( 0.0f, PendingFineTimeRemaining - Time.Delta );
		if ( PendingFineTimeRemaining > 0.0f )
			return;

		var player = Player.For( PlayerId );
		player?.ExpirePendingFine();
	}
}
