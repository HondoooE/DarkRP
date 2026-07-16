using Sandbox;

public static class DeathWeaponRestoreSystem
{
	const double RestoreLifetimeSeconds = 10.0 * 60.0;
	static readonly Dictionary<ulong, DeathLoadoutSnapshot> Snapshots = [];

	public static void RecordDeathLoadout( Player player )
	{
		if ( !Networking.IsHost || !player.IsValid() )
			return;

		var owner = player.Network.Owner;
		if ( owner is null )
			return;

		var loadout = player.GetComponent<PlayerLoadout>();
		if ( !loadout.IsValid() )
			return;

		var json = loadout.SerializeLoadout();
		if ( string.IsNullOrWhiteSpace( json ) )
			return;

		Snapshots[owner.SteamId] = new DeathLoadoutSnapshot( json, DateTime.UtcNow );
		CleanupExpired();
	}

	public static bool TryRestore( Connection actor, ulong targetSteamId )
	{
		if ( !Networking.IsHost || AdminSystem.Current?.HasAdminAccess( actor ) != true )
			return false;

		CleanupExpired();

		if ( !Snapshots.TryGetValue( targetSteamId, out var snapshot ) )
			return false;

		var target = Connection.All.FirstOrDefault( x => x.SteamId == targetSteamId );
		var player = Player.FindForConnection( target );
		if ( !player.IsValid() )
			return false;

		var loadout = player.GetComponent<PlayerLoadout>();
		if ( !loadout.IsValid() )
			return false;

		_ = loadout.ReplaceLoadoutAsync( snapshot.LoadoutJson );
		Snapshots.Remove( targetSteamId );
		return true;
	}

	public static bool TryRestoreByPlayerId( Connection actor, string playerId )
	{
		if ( !Guid.TryParse( playerId, out var id ) )
			return false;

		var player = Player.For( id );
		if ( !player.IsValid() )
			return false;

		return TryRestore( actor, (ulong)Math.Max( 0, player.SteamId ) );
	}

	static void CleanupExpired()
	{
		var now = DateTime.UtcNow;
		foreach ( var steamId in Snapshots.Where( x => (now - x.Value.Created).TotalSeconds > RestoreLifetimeSeconds ).Select( x => x.Key ).ToList() )
		{
			Snapshots.Remove( steamId );
		}
	}

	readonly record struct DeathLoadoutSnapshot( string LoadoutJson, DateTime Created );
}
