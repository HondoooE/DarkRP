public sealed partial class Player
{
	[Sync( SyncFlags.FromHost )] public bool IsTaserStunned { get; private set; }

	TimeUntil taserStunRemaining;

	public void ApplyTaserStun( float seconds, Player shooter = null )
	{
		if ( !Networking.IsHost )
			return;

		IsTaserStunned = true;
		taserStunRemaining = MathF.Max( 0.1f, seconds );

		if ( Network.Owner is { } targetConnection )
			Sandbox.UI.Notices.SendNotice( targetConnection, "bolt", Color.Cyan, "Du blev ramt af en taser.", 3 );

		if ( shooter.IsValid() && shooter.Network.Owner is { } shooterConnection )
			Sandbox.UI.Notices.SendNotice( shooterConnection, "bolt", Color.Cyan, $"Du ramte {DisplayName} med taseren.", 3 );
	}

	void UpdateTaserStun()
	{
		if ( !Networking.IsHost || !IsTaserStunned )
			return;

		if ( taserStunRemaining > 0 )
			return;

		IsTaserStunned = false;
	}
}
