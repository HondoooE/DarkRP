using Sandbox.UI;

public sealed class RoleplayLogSystem : GameObjectSystem<RoleplayLogSystem>, Component.INetworkListener
{
	const int MaxEntries = 2000;
	const int MaxQueryCount = 100;
	const float GrenadeDeathLinkSeconds = 3f;

	static long _nextId;
	readonly List<RoleplayLogEntry> _entries = [];
	List<RoleplayLogEntry> _visibleEntries = [];
	readonly List<PendingGrenadeLog> _pendingGrenades = [];

	public int Revision { get; private set; }

	public static IReadOnlyList<RoleplayLogEntry> VisibleEntries => Current?._visibleEntries ?? [];

	public static readonly RoleplayLogCategory[] Categories =
	[
		new( "adverts", "Adverts", ["Time", "Player", "Handling", "Besked"] ),
		new( "arrests", "Arrests [V]", ["Time", "Victim", "Cop", "I Handling", "Eftersøgt", "Årsag", "Weapons"] ),
		new( "car_deaths", "Car Deaths [V]", ["Time", "Victim", "Driver", "Vehicle", "Reason"] ),
		new( "car_jacks", "Car Jacks", ["Time", "Player", "Owner", "Vehicle", "Handling"] ),
		new( "car_warrants", "Car Warrants", ["Time", "Player", "Cop", "Vehicle", "Reason"] ),
		new( "connections", "Conn Disconnects", ["Time", "Player", "Handling", "Reason"] ),
		new( "deaths", "Deaths [V]", ["Time", "Victim", "Killer", "Weapon", "Handling", "Reason"] ),
		new( "demotes", "Demotes", ["Time", "Player", "Target", "Handling", "Reason"] ),
		new( "door_rams", "Door rams [V]", ["Time", "Cop", "Owner", "Door", "Reason"] ),
		new( "licenses", "Fartbøder [V]", ["Time", "Victim", "Cop", "Handling", "Reason"] ),
		new( "fines", "Fines", ["Time", "Receiver", "Cop", "Amount", "Result"] ),
		new( "grenades", "Grenades [V]", ["Time", "Player", "Weapon", "Handling", "Reason"] ),
		new( "jobs", "Job Changes", ["Time", "Player", "Tidligere Navn", "Nye Navn"] ),
		new( "lockpicks", "Lockpicks [V]", ["Time", "Player", "Owner", "Handling"] ),
		new( "name_changes", "Name changes", ["Time", "Player", "Handling", "Reason"] ),
		new( "orders", "Ordre [V]", ["Time", "Player", "Handling", "Reason"] ),
		new( "tazes", "Tazes [V]", ["Time", "Victim", "Cop", "Weapon", "Reason"] ),
		new( "unwarranted", "Unwanteds", ["Time", "Victim", "Cop", "Handling", "Reason"] ),
		new( "warrants", "Warrants [V]", ["Time", "Victim", "Cop", "Handling", "Reason"] )
	];

	public RoleplayLogSystem( Scene scene ) : base( scene )
	{
	}

	void Component.INetworkListener.OnActive( Connection channel )
	{
		AddConnection( channel, "Connected" );
	}

	void Component.INetworkListener.OnDisconnected( Connection channel )
	{
		AddConnection( channel, "Disconnected" );
	}

	public static RoleplayLogCategory GetCategory( string categoryId )
	{
		return Categories.FirstOrDefault( x => string.Equals( x.Id, categoryId, StringComparison.OrdinalIgnoreCase ) )
			?? Categories.First( x => x.Id == "arrests" );
	}

	public static void Add( string categoryId, Player actor = null, Player target = null, string action = null, string reason = null, string weapon = null, IEnumerable<RoleplayLogDetail> details = null )
	{
		if ( !Networking.IsHost || Current is null )
			return;

		Current.AddEntry( categoryId, actor, target, action, reason, weapon, details );
	}

	public static string GetRecentVisualEntriesJson( ulong steamId, int seconds )
	{
		if ( !Networking.IsHost || Current is null || steamId == 0 )
			return "[]";

		var cutoff = DateTimeOffset.UtcNow.AddSeconds( -Math.Max( 1, seconds ) ).ToUnixTimeSeconds();
		var entries = Current._entries
			.Where( entry => entry.UnixTime >= cutoff )
			.Where( IsVisualEntry )
			.Where( entry => IsPlayerInEntry( entry, steamId ) )
			.OrderByDescending( entry => entry.Id )
			.Take( 12 )
			.ToArray();

		return Json.Serialize( entries );
	}

	public static bool TryGetVisualPosition( long entryId, out Vector3 position )
	{
		position = default;

		if ( !Networking.IsHost || Current is null )
			return false;

		var entry = Current._entries.FirstOrDefault( x => x.Id == entryId );
		if ( entry is null || !IsVisualEntry( entry ) )
			return false;

		return TryGetVectorDetail( entry, "VisualVictimPosition", out position )
			|| TryGetVectorDetail( entry, "VisualPlayerPosition", out position )
			|| TryGetVectorDetail( entry, "VisualKillerPosition", out position )
			|| TryGetVectorDetail( entry, "VisualGrenadePosition", out position );
	}

	public static void AddDeath( Player victim, Player killer, string killerName, long killerSteamId, string weapon, string reason, Vector3 victimPosition = default, Vector3 killerPosition = default, Vector3 hitPosition = default )
	{
		if ( !Networking.IsHost || Current is null || !victim.IsValid() )
			return;

		var category = GetCategory( "deaths" );
		var entry = CreateBaseEntry( category );
		entry.TargetName = victim.DisplayName;
		entry.TargetSteamId = victim.SteamId;
		entry.TargetJob = victim.JobTitle;
		entry.ActorName = string.IsNullOrWhiteSpace( killerName ) ? "World" : killerName;
		entry.ActorSteamId = killerSteamId;
		entry.Action = "Killed";
		entry.Weapon = Clean( weapon );
		entry.Reason = Clean( reason );
		entry.Summary = $"{entry.ActorName} killed {entry.TargetName}";
		entry.Details.Add( new( "Victim", FormatPlayer( victim.DisplayName, victim.SteamId ) ) );
		entry.Details.Add( new( "VictimLicense", victim.HasWeaponLicense ? "Yes" : "No" ) );
		entry.Details.Add( new( "TargetInventory", FormatInventory( victim ) ) );
		entry.Details.Add( new( "Killer", killerSteamId > 0 ? $"{entry.ActorName} ({killerSteamId})" : entry.ActorName ) );
		entry.Details.Add( new( "I Handling", "No" ) );
		entry.Details.Add( new( "Handling", entry.Action ) );
		entry.Details.Add( new( "Eftersøgt", victim.IsWanted ? Clean( victim.WantedReason ) : "-" ) );
		entry.Details.Add( new( "Årsag", "-" ) );
		entry.Details.Add( new( "Weapon", entry.Weapon ) );
		entry.Details.Add( new( "Weapons", entry.Weapon ) );
		entry.Details.Add( new( "Reason", entry.Reason ) );
		entry.Details.Add( new( "VisualVictimPosition", FormatVector( victimPosition == default ? victim.WorldPosition : victimPosition ) ) );
		entry.Details.Add( new( "VisualKillerPosition", FormatVector( killerPosition ) ) );
		entry.Details.Add( new( "VisualHitPosition", FormatVector( hitPosition ) ) );
		entry.Details.Add( new( "VisualVictimRole", Clean( victim.JobTitle ) ) );
		entry.Details.Add( new( "VisualVictimWeapon", GetActiveWeaponName( victim ) ) );
		entry.Details.Add( new( "VisualVictimLastWeapon", GetLastWeaponName( victim ) ) );
		entry.Details.Add( new( "VisualVictimLastSwitch", GetLastWeaponSwitchTime( victim ) ) );
		entry.Details.Add( new( "VisualVictimModel", GetPlayerModelPath( victim ) ) );
		entry.Details.Add( new( "VisualVictimBodyGroups", GetPlayerBodyGroups( victim ) ) );
		entry.Details.Add( new( "VisualVictimClothingModels", GetPlayerClothingModels( victim ) ) );
		entry.Details.Add( new( "VisualVictimYaw", GetPlayerYaw( victim ) ) );
		entry.Details.Add( new( "VisualVictimEyeYaw", GetPlayerEyeYaw( victim ) ) );
		entry.Details.Add( new( "VisualVictimEyePitch", GetPlayerEyePitch( victim ) ) );
		entry.Details.Add( new( "VisualVictimEyePosition", GetPlayerEyePosition( victim ) ) );
		entry.Details.Add( new( "VisualVictimEyeForward", GetPlayerEyeForward( victim ) ) );
		entry.Details.Add( new( "VisualVictimHoldType", GetPlayerHoldType( victim ) ) );
		entry.Details.Add( new( "VisualKillerRole", killer.IsValid() ? Clean( killer.JobTitle ) : "-" ) );
		entry.Details.Add( new( "VisualKillerWeapon", killer.IsValid() ? GetActiveWeaponName( killer ) : "-" ) );
		entry.Details.Add( new( "VisualKillerLastWeapon", killer.IsValid() ? GetLastWeaponName( killer ) : "-" ) );
		entry.Details.Add( new( "VisualKillerLastSwitch", killer.IsValid() ? GetLastWeaponSwitchTime( killer ) : "-" ) );
		entry.Details.Add( new( "VisualKillerModel", killer.IsValid() ? GetPlayerModelPath( killer ) : "-" ) );
		entry.Details.Add( new( "VisualKillerBodyGroups", killer.IsValid() ? GetPlayerBodyGroups( killer ) : "0" ) );
		entry.Details.Add( new( "VisualKillerClothingModels", killer.IsValid() ? GetPlayerClothingModels( killer ) : "" ) );
		entry.Details.Add( new( "VisualKillerYaw", killer.IsValid() ? GetPlayerYaw( killer ) : "0" ) );
		entry.Details.Add( new( "VisualKillerEyeYaw", killer.IsValid() ? GetPlayerEyeYaw( killer ) : "0" ) );
		entry.Details.Add( new( "VisualKillerEyePitch", killer.IsValid() ? GetPlayerEyePitch( killer ) : "0" ) );
		entry.Details.Add( new( "VisualKillerEyePosition", killer.IsValid() ? GetPlayerEyePosition( killer ) : "" ) );
		entry.Details.Add( new( "VisualKillerEyeForward", killer.IsValid() ? GetPlayerEyeForward( killer ) : "" ) );
		entry.Details.Add( new( "VisualKillerHoldType", killer.IsValid() ? GetPlayerHoldType( killer ) : "0" ) );
		Current.AddPendingGrenadeVisualDetails( entry, killerSteamId, reason );

		Current.Store( entry );
	}

	public static void AddConnection( Connection connection, string action )
	{
		if ( !Networking.IsHost || Current is null || connection is null )
			return;

		var category = GetCategory( "connections" );
		var entry = CreateBaseEntry( category );
		entry.ActorName = connection.DisplayName;
		entry.ActorSteamId = connection.SteamId;
		entry.Action = action;
		entry.Summary = $"{connection.DisplayName} {action.ToLowerInvariant()}";
		entry.Details.Add( new( "Player", $"{connection.DisplayName} ({connection.SteamId})" ) );
		entry.Details.Add( new( "Handling", action ) );
		Current.Store( entry );
	}

	public static void AddAdvert( Player player, string message )
	{
		if ( !Networking.IsHost || Current is null || !player.IsValid() )
			return;

		message = Clean( message );

		var category = GetCategory( "adverts" );
		var entry = CreateBaseEntry( category );
		entry.ActorName = player.DisplayName;
		entry.ActorSteamId = player.SteamId;
		entry.ActorJob = player.JobTitle;
		entry.Action = "Advert";
		entry.Reason = message;
		entry.Summary = $"{entry.ActorName} adverted";
		entry.Details.Add( new( "Player", FormatPlayer( player.DisplayName, player.SteamId ) ) );
		entry.Details.Add( new( "Handling", entry.Action ) );
		entry.Details.Add( new( "Besked", message ) );

		Current.Store( entry );
	}

	public static void AddLockpick( Player player, string ownerName, long ownerSteamId = 0, Vector3 doorPosition = default )
	{
		if ( !Networking.IsHost || Current is null || !player.IsValid() )
			return;

		ownerName = Clean( ownerName );

		var category = GetCategory( "lockpicks" );
		var entry = CreateBaseEntry( category );
		entry.ActorName = player.DisplayName;
		entry.ActorSteamId = player.SteamId;
		entry.ActorJob = player.JobTitle;
		entry.TargetName = ownerName;
		entry.TargetSteamId = ownerSteamId;
		entry.Action = "-";
		entry.Summary = $"{entry.ActorName} lockpicked {ownerName}";
		entry.Details.Add( new( "Player", FormatPlayer( player.DisplayName, player.SteamId ) ) );
		entry.Details.Add( new( "Owner", ownerSteamId > 0 ? FormatPlayer( ownerName, ownerSteamId ) : ownerName ) );
		entry.Details.Add( new( "Handling", "-" ) );
		AddPlayerVisualDetails( entry, "Player", player, player.WorldPosition );
		entry.Details.Add( new( "VisualDoorPosition", FormatVector( doorPosition ) ) );

		Current.Store( entry );
	}

	public static void AddFineResult( Player cop, Player receiver, int amount, string result )
	{
		if ( !Networking.IsHost || Current is null || !receiver.IsValid() )
			return;

		var category = GetCategory( "fines" );
		var entry = CreateBaseEntry( category );
		entry.ActorName = PlayerName( cop );
		entry.ActorSteamId = cop?.SteamId ?? 0;
		entry.ActorJob = cop?.JobTitle;
		entry.TargetName = receiver.DisplayName;
		entry.TargetSteamId = receiver.SteamId;
		entry.TargetJob = receiver.JobTitle;
		entry.Action = Clean( result );
		entry.Reason = amount.ToString();
		entry.Summary = $"{entry.TargetName} fine {entry.Action}";
		entry.Details.Add( new( "Receiver", FormatPlayer( receiver.DisplayName, receiver.SteamId ) ) );
		entry.Details.Add( new( "Cop", entry.ActorSteamId > 0 ? FormatPlayer( entry.ActorName, entry.ActorSteamId ) : Clean( entry.ActorName ) ) );
		entry.Details.Add( new( "Amount", amount.ToString() ) );
		entry.Details.Add( new( "Result", entry.Action ) );

		Current.Store( entry );
	}

	public static void AddGrenadeExplosion( Player attacker, Vector3 position, float radius )
	{
		if ( !Networking.IsHost || Current is null || !attacker.IsValid() )
			return;

		Current.TrackGrenadeLog( attacker.SteamId, position, radius );
	}

	void AddEntry( string categoryId, Player actor, Player target, string action, string reason, string weapon, IEnumerable<RoleplayLogDetail> details )
	{
		var category = GetCategory( categoryId );
		var entry = CreateBaseEntry( category );
		entry.ActorName = PlayerName( actor );
		entry.ActorSteamId = actor?.SteamId ?? 0;
		entry.ActorJob = actor?.JobTitle;
		entry.TargetName = PlayerName( target );
		entry.TargetSteamId = target?.SteamId ?? 0;
		entry.TargetJob = target?.JobTitle;
		entry.Action = Clean( action );
		entry.Reason = Clean( reason );
		entry.Weapon = Clean( weapon );
		entry.Summary = BuildSummary( entry );

		if ( target.IsValid() )
		{
			entry.Details.Add( new( "Victim", FormatPlayer( target.DisplayName, target.SteamId ) ) );
			entry.Details.Add( new( "VictimLicense", target.HasWeaponLicense ? "Yes" : "No" ) );
			entry.Details.Add( new( "TargetInventory", FormatInventory( target ) ) );
		}

		if ( actor.IsValid() )
		{
			entry.Details.Add( new( "Cop", FormatPlayer( actor.DisplayName, actor.SteamId ) ) );
			entry.Details.Add( new( "CopLicense", actor.HasWeaponLicense ? "Yes" : "No" ) );
			entry.Details.Add( new( "ActorInventory", FormatInventory( actor ) ) );
		}

		entry.Details.Add( new( "I Handling", "No" ) );
		entry.Details.Add( new( "Handling", entry.Action ) );
		entry.Details.Add( new( "Eftersøgt", target?.IsWanted == true ? Clean( target.WantedReason ) : "-" ) );
		entry.Details.Add( new( "Årsag", "-" ) );
		entry.Details.Add( new( "Weapons", entry.Weapon ) );
		entry.Details.Add( new( "Inventory", FormatInventory( target ) ) );

		foreach ( var detail in details ?? [] )
		{
			if ( string.IsNullOrWhiteSpace( detail?.Label ) )
				continue;

			entry.Details.Add( new( Clean( detail.Label ), CleanDetailValue( detail.Value ) ) );
		}

		if ( string.Equals( category.Id, "arrests", StringComparison.OrdinalIgnoreCase ) )
		{
			AddPlayerVisualDetails( entry, "Victim", target, target.IsValid() ? target.WorldPosition : default );
			AddPlayerVisualDetails( entry, "Killer", actor, actor.IsValid() ? actor.WorldPosition : default );
		}

		Store( entry );
	}

	void Store( RoleplayLogEntry entry )
	{
		if ( entry is null )
			return;

		_entries.Add( entry );

		while ( _entries.Count > MaxEntries )
			_entries.RemoveAt( 0 );
	}

	void TrackGrenadeLog( long attackerSteamId, Vector3 position, float radius )
	{
		_pendingGrenades.Add( new PendingGrenadeLog( attackerSteamId, position, radius, DateTimeOffset.UtcNow ) );
		CleanupPendingGrenades();
	}

	void AddPendingGrenadeVisualDetails( RoleplayLogEntry entry, long attackerSteamId, string damageTags )
	{
		if ( entry is null || !IsGrenadeDamage( damageTags ) || attackerSteamId <= 0 )
			return;

		CleanupPendingGrenades();

		var pending = _pendingGrenades
			.LastOrDefault( x => x.AttackerSteamId == attackerSteamId );

		if ( pending is null )
			return;

		entry.Details.Add( new( "VisualGrenadePosition", FormatVector( pending.Position ) ) );
		entry.Details.Add( new( "VisualGrenadeRadius", pending.Radius.ToString( "0.###" ) ) );
	}

	void CleanupPendingGrenades()
	{
		var now = DateTimeOffset.UtcNow;
		_pendingGrenades.RemoveAll( x => (now - x.CreatedAt).TotalSeconds > GrenadeDeathLinkSeconds );
	}

	static bool IsGrenadeDamage( string damageTags )
	{
		return !string.IsNullOrWhiteSpace( damageTags )
			&& damageTags.Contains( DamageTags.Grenade, StringComparison.OrdinalIgnoreCase );
	}

	static RoleplayLogEntry CreateBaseEntry( RoleplayLogCategory category )
	{
		var now = DateTimeOffset.UtcNow;
		return new RoleplayLogEntry
		{
			Id = ++_nextId,
			UnixTime = now.ToUnixTimeSeconds(),
			CategoryId = category.Id,
			CategoryName = category.Title
		};
	}

	static string BuildSummary( RoleplayLogEntry entry )
	{
		var target = string.IsNullOrWhiteSpace( entry.TargetName ) ? "Unknown" : entry.TargetName;
		var actor = string.IsNullOrWhiteSpace( entry.ActorName ) ? "System" : entry.ActorName;
		var action = string.IsNullOrWhiteSpace( entry.Action ) ? "Logged" : entry.Action;
		return $"{actor} {action.ToLowerInvariant()} {target}";
	}

	static string PlayerName( Player player ) => player.IsValid() ? player.DisplayName : "";
	static string FormatPlayer( string name, long steamId ) => steamId > 0 ? $"{Clean( name )} ({steamId})" : Clean( name );

	static string FormatInventory( Player player )
	{
		if ( !player.IsValid() )
			return "-";

		var inventory = player.GetComponent<RoleplayInventory>();
		if ( !inventory.IsValid() || inventory.Entries.Count == 0 )
			return "-";

		return string.Join( ", ", inventory.Entries
			.Select( entry => entry.Amount > 1 ? $"{entry.DisplayName} x{entry.Amount}" : entry.DisplayName )
			.Where( value => !string.IsNullOrWhiteSpace( value ) ) );
	}

	static string GetActiveWeaponName( Player player )
	{
		var inventory = player.IsValid() ? player.GetComponent<PlayerInventory>() : null;
		return inventory.IsValid() ? PlayerInventory.GetCarryableName( inventory.ActiveWeapon ) : "-";
	}

	static string GetLastWeaponName( Player player )
	{
		var inventory = player.IsValid() ? player.GetComponent<PlayerInventory>() : null;
		return inventory.IsValid() ? Clean( inventory.LastWeaponName ) : "-";
	}

	static string GetLastWeaponSwitchTime( Player player )
	{
		var inventory = player.IsValid() ? player.GetComponent<PlayerInventory>() : null;
		return inventory.IsValid() ? Clean( inventory.LastWeaponSwitchTime ) : "-";
	}

	static string GetPlayerModelPath( Player player )
	{
		var renderer = player.IsValid() ? player.Body?.GetComponent<SkinnedModelRenderer>( true ) : null;
		var modelPath = renderer?.Model?.ResourceName ?? renderer?.Model?.Name;
		return Clean( modelPath );
	}

	static string GetPlayerBodyGroups( Player player )
	{
		var renderer = player.IsValid() ? player.Body?.GetComponent<SkinnedModelRenderer>( true ) : null;
		return renderer.IsValid() ? renderer.BodyGroups.ToString() : "0";
	}

	static string GetPlayerClothingModels( Player player )
	{
		if ( !player.IsValid() || !player.Body.IsValid() )
			return "";

		return string.Join( "|", player.Body.Children
			.Where( child => child.Tags.Has( "clothing" ) )
			.SelectMany( child => child.Components.GetAll<SkinnedModelRenderer>() )
			.Select( renderer => renderer.Model?.ResourceName ?? renderer.Model?.Name )
			.Where( value => !string.IsNullOrWhiteSpace( value ) ) );
	}

	static string GetPlayerYaw( Player player )
	{
		return player.IsValid() ? player.WorldRotation.Angles().yaw.ToString( "0.###" ) : "0";
	}

	static string GetPlayerEyeYaw( Player player )
	{
		return player.IsValid() && player.Controller.IsValid() ? player.Controller.EyeAngles.yaw.ToString( "0.###" ) : GetPlayerYaw( player );
	}

	static string GetPlayerEyePitch( Player player )
	{
		return player.IsValid() && player.Controller.IsValid() ? player.Controller.EyeAngles.pitch.ToString( "0.###" ) : "0";
	}

	static string GetPlayerEyePosition( Player player )
	{
		return player.IsValid() ? FormatVector( player.EyeTransform.Position ) : "";
	}

	static string GetPlayerEyeForward( Player player )
	{
		return player.IsValid() ? FormatVector( player.EyeTransform.Rotation.Forward ) : "";
	}

	static string GetPlayerHoldType( Player player )
	{
		var inventory = player.IsValid() ? player.GetComponent<PlayerInventory>() : null;
		var weapon = inventory.IsValid() ? inventory.ActiveWeapon : null;
		return weapon.IsValid() ? ((int)weapon.HoldType).ToString() : "0";
	}

	static void AddPlayerVisualDetails( RoleplayLogEntry entry, string side, Player player, Vector3 position )
	{
		if ( entry is null || !player.IsValid() )
			return;

		entry.Details.Add( new( $"Visual{side}Position", FormatVector( position == default ? player.WorldPosition : position ) ) );
		entry.Details.Add( new( $"Visual{side}Role", Clean( player.JobTitle ) ) );
		entry.Details.Add( new( $"Visual{side}Weapon", GetActiveWeaponName( player ) ) );
		entry.Details.Add( new( $"Visual{side}LastWeapon", GetLastWeaponName( player ) ) );
		entry.Details.Add( new( $"Visual{side}LastSwitch", GetLastWeaponSwitchTime( player ) ) );
		entry.Details.Add( new( $"Visual{side}Model", GetPlayerModelPath( player ) ) );
		entry.Details.Add( new( $"Visual{side}BodyGroups", GetPlayerBodyGroups( player ) ) );
		entry.Details.Add( new( $"Visual{side}ClothingModels", GetPlayerClothingModels( player ) ) );
		entry.Details.Add( new( $"Visual{side}Yaw", GetPlayerYaw( player ) ) );
		entry.Details.Add( new( $"Visual{side}EyeYaw", GetPlayerEyeYaw( player ) ) );
		entry.Details.Add( new( $"Visual{side}EyePitch", GetPlayerEyePitch( player ) ) );
		entry.Details.Add( new( $"Visual{side}EyePosition", GetPlayerEyePosition( player ) ) );
		entry.Details.Add( new( $"Visual{side}EyeForward", GetPlayerEyeForward( player ) ) );
		entry.Details.Add( new( $"Visual{side}HoldType", GetPlayerHoldType( player ) ) );
	}

	static string FormatVector( Vector3 value )
	{
		if ( value == default )
			return "";

		return $"{value.x:0.###},{value.y:0.###},{value.z:0.###}";
	}

	static bool IsVisualEntry( RoleplayLogEntry entry )
	{
		return entry is not null
			&& GetCategory( entry.CategoryId ).Title.Contains( "[V]", StringComparison.OrdinalIgnoreCase )
			&& (HasDetail( entry, "VisualVictimPosition" )
				|| HasDetail( entry, "VisualPlayerPosition" )
				|| HasDetail( entry, "VisualKillerPosition" )
				|| HasDetail( entry, "VisualGrenadePosition" ));
	}

	static bool IsPlayerInEntry( RoleplayLogEntry entry, ulong steamId )
	{
		return entry is not null
			&& (entry.ActorSteamId == (long)steamId
				|| entry.TargetSteamId == (long)steamId
				|| (entry.Details?.Any( detail => ContainsSteamId( detail?.Value, steamId ) ) ?? false));
	}

	static bool HasDetail( RoleplayLogEntry entry, string label )
	{
		return !string.IsNullOrWhiteSpace( GetRawDetailValue( entry, label ) );
	}

	static string GetRawDetailValue( RoleplayLogEntry entry, string label )
	{
		return entry?.Details?.LastOrDefault( detail => string.Equals( detail.Label, label, StringComparison.OrdinalIgnoreCase ) )?.Value;
	}

	static bool ContainsSteamId( string value, ulong steamId )
	{
		return !string.IsNullOrWhiteSpace( value )
			&& value.Contains( steamId.ToString(), StringComparison.OrdinalIgnoreCase );
	}

	static bool TryGetVectorDetail( RoleplayLogEntry entry, string label, out Vector3 value )
	{
		value = default;
		var raw = GetRawDetailValue( entry, label );
		if ( string.IsNullOrWhiteSpace( raw ) )
			return false;

		var parts = raw.Split( ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
		if ( parts.Length != 3 )
			return false;

		if ( !float.TryParse( parts[0], out var x ) || !float.TryParse( parts[1], out var y ) || !float.TryParse( parts[2], out var z ) )
			return false;

		value = new Vector3( x, y, z );
		return true;
	}

	static string Clean( string value )
	{
		value = string.Join( " ", (value ?? string.Empty).Trim().Split( ' ', StringSplitOptions.RemoveEmptyEntries ) );
		return string.IsNullOrWhiteSpace( value ) ? "-" : value.Truncate( 300 );
	}

	static string CleanDetailValue( string value )
	{
		value = string.Join( " ", (value ?? string.Empty).Trim().Split( ' ', StringSplitOptions.RemoveEmptyEntries ) );
		return value.Truncate( 300 );
	}

	[Rpc.Host]
	public static void RequestEntries( string categoryId, int skip, int count, string filter )
	{
		if ( AdminSystem.Current?.HasAdminAccess( Rpc.Caller ) != true || Current is null )
			return;

		Current.SendEntries( Rpc.Caller, categoryId, skip, count, filter );
	}

	void SendEntries( Connection connection, string categoryId, int skip, int count, string filter )
	{
		if ( connection is null )
			return;

		var category = GetCategory( categoryId );
		skip = Math.Max( 0, skip );
		count = Math.Clamp( count, 1, MaxQueryCount );
		filter = filter?.Trim();

		var query = _entries
			.Where( x => string.Equals( x.CategoryId, category.Id, StringComparison.OrdinalIgnoreCase ) );

		if ( !string.IsNullOrWhiteSpace( filter ) )
		{
			query = query.Where( x => MatchesFilter( x, filter ) );
		}

		var results = query
			.OrderByDescending( x => x.Id )
			.Skip( skip )
			.Take( count )
			.ToArray();

		var payload = Json.Serialize( results );

		using ( Rpc.FilterInclude( connection ) )
		{
			ReceiveEntries( category.Id, payload, skip > 0 );
		}
	}

	static bool MatchesFilter( RoleplayLogEntry entry, string filter )
	{
		return Contains( entry.ActorName, filter )
			|| Contains( entry.TargetName, filter )
			|| Contains( entry.Action, filter )
			|| Contains( entry.Reason, filter )
			|| Contains( entry.Weapon, filter )
			|| Contains( entry.Summary, filter )
			|| entry.ActorSteamId.ToString().Contains( filter, StringComparison.OrdinalIgnoreCase )
			|| entry.TargetSteamId.ToString().Contains( filter, StringComparison.OrdinalIgnoreCase );
	}

	static bool Contains( string value, string filter )
	{
		return !string.IsNullOrWhiteSpace( value )
			&& value.Contains( filter, StringComparison.OrdinalIgnoreCase );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void ReceiveEntries( string categoryId, string payload, bool append )
	{
		if ( Current is null )
			return;

		var entries = Json.Deserialize<List<RoleplayLogEntry>>( payload ) ?? [];

		if ( append )
			Current._visibleEntries.AddRange( entries );
		else
			Current._visibleEntries = entries;

		Current.Revision++;
	}

	sealed record PendingGrenadeLog( long AttackerSteamId, Vector3 Position, float Radius, DateTimeOffset CreatedAt );
}
