using System.Text.Json;
using System.Text.RegularExpressions;
using Sandbox.UI;

public sealed class GangManager : Component
{
	public const int CreateCost = 50000;
	public const int MaxNameLength = 7;
	const string EmptyGangsJson = "[]";

	static readonly JsonSerializerOptions JsonOptions = new()
	{
		WriteIndented = false
	};

	static readonly string[] BlockedNameParts =
	[
		"nigger",
		"nigga",
		"faggot",
		"retard",
		"hitler",
		"nazi"
	];

	[Property, Sync( SyncFlags.FromHost ), Change( nameof( OnGangsJsonChanged ) )]
	public string GangsJson { get; private set; } = EmptyGangsJson;

	[Property, Sync( SyncFlags.FromHost )]
	public int Revision { get; private set; }

	List<GangEntry> CachedGangs;
	bool _loadedSql;

	public static GangManager Current => Game.ActiveScene?.Get<GangManager>();

	public IReadOnlyList<GangEntry> Gangs => GetCachedGangs();

	protected override void OnStart()
	{
		EnsureLoaded();
	}

	public static GangManager Ensure( Scene scene )
	{
		if ( scene is null )
			return null;

		var existing = scene.Get<GangManager>();
		if ( existing.IsValid() )
			return existing;

		var go = new GameObject( true, "Gang Manager" );
		var manager = go.AddComponent<GangManager>();
		go.NetworkSpawn( null );
		go.Network.SetOwnerTransfer( OwnerTransfer.Fixed );
		return manager;
	}

	public void OpenMenuFor( Connection connection )
	{
		if ( connection is null )
			return;

		using ( Rpc.FilterInclude( connection ) )
		{
			OpenGangMenuClient();
		}
	}

	[Rpc.Broadcast]
	void OpenGangMenuClient()
	{
		if ( Application.IsDedicatedServer )
			return;

		GangMenu.Open();
	}

	[Rpc.Host]
	public void RequestCreateGang( string name )
	{
		var player = Player.FindForConnection( Rpc.Caller );
		if ( !player.IsValid() )
			return;

		if ( IsInGang( player.PlayerData ) )
		{
			SendNotice( Rpc.Caller, Color.Red, "Du er allerede med i et gang." );
			return;
		}

		if ( !TryNormalizeName( name, out var normalizedName, out var error ) )
		{
			SendNotice( Rpc.Caller, Color.Red, error );
			return;
		}

		var gangs = GetCachedGangs().ToList();
		if ( gangs.Any( x => string.Equals( x.Name, normalizedName, StringComparison.OrdinalIgnoreCase ) ) )
		{
			SendNotice( Rpc.Caller, Color.Red, "Det gang-navn er allerede taget." );
			return;
		}

		if ( !player.TryTakeMoney( CreateCost ) )
		{
			SendNotice( Rpc.Caller, Color.Red, $"Du mangler ${CreateCost:n0} for at oprette et gang." );
			return;
		}

		var steamId = player.SteamId;
		gangs.Add( new GangEntry
		{
			Name = normalizedName,
			OwnerSteamId = steamId,
			Members = [steamId],
			Invites = []
		} );

		SetGangs( gangs );
		SetPlayerGangName( player.PlayerData, normalizedName );
		SendNotice( Rpc.Caller, Color.Green, $"Ganget {normalizedName} blev oprettet." );
	}

	[Rpc.Host]
	public void RequestLeaveGang()
	{
		var player = Player.FindForConnection( Rpc.Caller );
		if ( !player.IsValid() || !TryGetPlayerGang( player.PlayerData, out var gang ) )
			return;

		var gangs = GetCachedGangs().ToList();
		var existing = gangs.FirstOrDefault( x => string.Equals( x.Name, gang.Name, StringComparison.OrdinalIgnoreCase ) );
		if ( existing is null )
			return;

		if ( existing.OwnerSteamId == player.SteamId )
		{
			foreach ( var memberSteamId in existing.Members )
			{
				SetPlayerGangName( FindPlayerData( memberSteamId ), "" );
			}

			gangs.Remove( existing );
			SetGangs( gangs );
			SendNotice( Rpc.Caller, Color.Green, $"Du oploste {existing.Name}." );
			return;
		}

		existing.Members.RemoveAll( x => x == player.SteamId );
		SetPlayerGangName( player.PlayerData, "" );
		SetGangs( gangs );
		SendNotice( Rpc.Caller, Color.Green, $"Du forlod {existing.Name}." );
	}

	[Rpc.Host]
	public void RequestInvite( Guid targetPlayerId )
	{
		var owner = Player.FindForConnection( Rpc.Caller );
		if ( !owner.IsValid() || !TryGetPlayerGang( owner.PlayerData, out var gang ) || gang.OwnerSteamId != owner.SteamId )
			return;

		var targetData = PlayerData.For( targetPlayerId );
		var target = Player.For( targetPlayerId );
		if ( !targetData.IsValid() || !target.IsValid() || target.SteamId == owner.SteamId )
		{
			SendNotice( Rpc.Caller, Color.Red, "Vælg en gyldig spiller." );
			return;
		}

		if ( IsInGang( targetData ) )
		{
			SendNotice( Rpc.Caller, Color.Red, $"{targetData.DisplayName} er allerede med i et gang." );
			return;
		}

		var gangs = GetCachedGangs().ToList();
		var existing = gangs.FirstOrDefault( x => string.Equals( x.Name, gang.Name, StringComparison.OrdinalIgnoreCase ) );
		if ( existing is null )
			return;

		if ( existing.Invites.Any( x => x.TargetSteamId == target.SteamId ) )
		{
			SendNotice( Rpc.Caller, Color.Yellow, $"{targetData.DisplayName} er allerede inviteret." );
			return;
		}

		existing.Invites.Add( new GangInvite
		{
			TargetSteamId = target.SteamId,
			InviterSteamId = owner.SteamId,
			InviterName = owner.DisplayName
		} );

		SetGangs( gangs );
		SendNotice( Rpc.Caller, Color.Green, $"Inviterede {targetData.DisplayName} til {existing.Name}." );
		if ( target.Network.Owner is { } targetConnection )
			SendNotice( targetConnection, Color.Green, $"Du er inviteret til {existing.Name}." );
	}

	[Rpc.Host]
	public void RequestAcceptInvite( string gangName )
	{
		var player = Player.FindForConnection( Rpc.Caller );
		if ( !player.IsValid() || IsInGang( player.PlayerData ) )
			return;

		var gangs = GetCachedGangs().ToList();
		var gang = gangs.FirstOrDefault( x => string.Equals( x.Name, gangName, StringComparison.OrdinalIgnoreCase ) );
		if ( gang is null )
			return;

		var invite = gang.Invites.FirstOrDefault( x => x.TargetSteamId == player.SteamId );
		if ( invite is null )
		{
			SendNotice( Rpc.Caller, Color.Red, "Den invitation findes ikke længere." );
			return;
		}

		gang.Invites.RemoveAll( x => x.TargetSteamId == player.SteamId );
		if ( !gang.Members.Contains( player.SteamId ) )
			gang.Members.Add( player.SteamId );

		SetPlayerGangName( player.PlayerData, gang.Name );
		SetGangs( gangs );
		SendNotice( Rpc.Caller, Color.Green, $"Du joinede {gang.Name}." );
	}

	[Rpc.Host]
	public void RequestDeclineInvite( string gangName )
	{
		var player = Player.FindForConnection( Rpc.Caller );
		if ( !player.IsValid() )
			return;

		var gangs = GetCachedGangs().ToList();
		var gang = gangs.FirstOrDefault( x => string.Equals( x.Name, gangName, StringComparison.OrdinalIgnoreCase ) );
		if ( gang is null )
			return;

		gang.Invites.RemoveAll( x => x.TargetSteamId == player.SteamId );
		SetGangs( gangs );
		SendNotice( Rpc.Caller, Color.Yellow, $"Invitationen til {gang.Name} blev afvist." );
	}

	[Rpc.Host]
	public void RequestKickMember( long targetSteamId )
	{
		var owner = Player.FindForConnection( Rpc.Caller );
		if ( !owner.IsValid() || !TryGetPlayerGang( owner.PlayerData, out var gang ) || gang.OwnerSteamId != owner.SteamId )
			return;

		if ( targetSteamId == owner.SteamId )
			return;

		var gangs = GetCachedGangs().ToList();
		var existing = gangs.FirstOrDefault( x => string.Equals( x.Name, gang.Name, StringComparison.OrdinalIgnoreCase ) );
		if ( existing is null || !existing.Members.Contains( targetSteamId ) )
			return;

		existing.Members.RemoveAll( x => x == targetSteamId );
		SetPlayerGangName( FindPlayerData( targetSteamId ), "" );
		SetGangs( gangs );
		SendNotice( Rpc.Caller, Color.Green, "Medlemmet blev smidt ud." );
	}

	public bool TryGetPlayerGang( PlayerData playerData, out GangEntry gang )
	{
		gang = null;
		if ( !playerData.IsValid() || string.IsNullOrWhiteSpace( playerData.GangName ) )
			return false;

		gang = GetCachedGangs().FirstOrDefault( x => string.Equals( x.Name, playerData.GangName, StringComparison.OrdinalIgnoreCase ) );
		return gang is not null;
	}

	public IReadOnlyList<GangEntry> GetInvitesFor( long steamId )
	{
		if ( steamId <= 0 )
			return [];

		return GetCachedGangs()
			.Where( x => x.Invites.Any( invite => invite.TargetSteamId == steamId ) )
			.ToArray();
	}

	public static bool TryNormalizeName( string value, out string normalizedName, out string error )
	{
		normalizedName = Regex.Replace( value ?? string.Empty, @"\s+", "" ).Trim().ToUpperInvariant();
		error = $"Gang-navn skal være 1-{MaxNameLength} bogstaver eller tal.";

		if ( string.IsNullOrWhiteSpace( normalizedName ) || normalizedName.Length > MaxNameLength )
			return false;

		if ( !normalizedName.All( char.IsLetterOrDigit ) )
		{
			error = "Gang-navn må kun indeholde bogstaver og tal.";
			return false;
		}

		var nameToCheck = normalizedName;
		if ( BlockedNameParts.Any( x => nameToCheck.Contains( x, StringComparison.OrdinalIgnoreCase ) ) )
		{
			error = "Gang-navn må ikke indeholde stødende ord.";
			return false;
		}

		error = null;
		return true;
	}

	void SetGangs( IReadOnlyList<GangEntry> gangs )
	{
		if ( !Networking.IsHost )
			return;

		var cleaned = gangs
			.Where( x => !string.IsNullOrWhiteSpace( x.Name ) && x.OwnerSteamId > 0 )
			.Select( x => new GangEntry
			{
				Name = x.Name,
				OwnerSteamId = x.OwnerSteamId,
				Members = (x.Members ?? []).Where( id => id > 0 ).Distinct().ToList(),
				Invites = (x.Invites ?? []).Where( invite => invite.TargetSteamId > 0 ).ToList()
			} )
			.Where( x => x.Members.Count > 0 )
			.DistinctBy( x => x.Name, StringComparer.OrdinalIgnoreCase )
			.ToList();

		CachedGangs = cleaned;
		GangsJson = JsonSerializer.Serialize( cleaned, JsonOptions );
		Revision++;
		SaveSql( cleaned );
	}

	void OnGangsJsonChanged( string oldValue, string newValue )
	{
		CachedGangs = null;
	}

	List<GangEntry> GetCachedGangs()
	{
		EnsureLoaded();

		if ( CachedGangs is not null )
			return CachedGangs;

		CachedGangs = ParseGangs( GangsJson );
		return CachedGangs;
	}

	void EnsureLoaded()
	{
		if ( _loadedSql || !Networking.IsHost )
			return;

		_loadedSql = true;
		if ( !TryLoadSql( out var gangs ) )
			return;

		CachedGangs = gangs;
		GangsJson = JsonSerializer.Serialize( gangs, JsonOptions );
		Revision++;
	}

	static bool TryLoadSql( out List<GangEntry> gangs )
	{
		gangs = [];

		if ( !DarkRpDatabase.IsAvailable )
			return false;

		try
		{
			foreach ( var row in DarkRpDatabase.Query( "SELECT name, owner_steam_id FROM drp_gangs;" ) )
			{
				gangs.Add( new GangEntry
				{
					Name = row["name"] as string,
					OwnerSteamId = Convert.ToInt64( row["owner_steam_id"] ),
					Members = [],
					Invites = []
				} );
			}

			foreach ( var row in DarkRpDatabase.Query( "SELECT gang_name, steam_id FROM drp_gang_members;" ) )
			{
				var gang = gangs.FirstOrDefault( x => string.Equals( x.Name, row["gang_name"] as string, StringComparison.OrdinalIgnoreCase ) );
				if ( gang is not null )
					gang.Members.Add( Convert.ToInt64( row["steam_id"] ) );
			}

			gangs = gangs.Where( x => x.Members.Count > 0 ).ToList();
			return true;
		}
		catch ( Exception ex )
		{
			Log.Warning( ex, "[GangManager] Failed to load gangs from SQL." );
			return false;
		}
	}

	static bool SaveSql( IReadOnlyList<GangEntry> gangs )
	{
		if ( !DarkRpDatabase.IsAvailable )
			return false;

		try
		{
			var statements = new List<DarkRpDatabase.Statement>
			{
				new( "DELETE FROM drp_gang_members;" ),
				new( "DELETE FROM drp_gangs;" )
			};

			foreach ( var gang in gangs )
			{
				statements.Add( new DarkRpDatabase.Statement( """
					INSERT INTO drp_gangs (name, owner_steam_id, created_at, updated_at)
					VALUES (@name, @owner_steam_id, @now, @now);
					""", new Dictionary<string, object>
					{
						["@name"] = gang.Name,
						["@owner_steam_id"] = gang.OwnerSteamId,
						["@now"] = DateTime.UtcNow
					} ) );

				foreach ( var memberSteamId in gang.Members ?? [] )
				{
					statements.Add( new DarkRpDatabase.Statement( """
						INSERT INTO drp_gang_members (gang_name, steam_id)
						VALUES (@gang_name, @steam_id);
						""", new Dictionary<string, object>
						{
							["@gang_name"] = gang.Name,
							["@steam_id"] = memberSteamId
						} ) );
				}

			}

			DarkRpDatabase.ExecuteTransaction( statements );
			return true;
		}
		catch ( Exception ex )
		{
			Log.Warning( ex, "[GangManager] Failed to save gangs to SQL." );
			return false;
		}
	}

	static List<GangEntry> ParseGangs( string json )
	{
		if ( string.IsNullOrWhiteSpace( json ) )
			return [];

		try
		{
			return JsonSerializer.Deserialize<List<GangEntry>>( json ) ?? [];
		}
		catch ( JsonException )
		{
			return [];
		}
	}

	static bool IsInGang( PlayerData playerData )
	{
		return playerData.IsValid() && !string.IsNullOrWhiteSpace( playerData.GangName );
	}

	static PlayerData FindPlayerData( long steamId )
	{
		return PlayerData.All.FirstOrDefault( x => x.SteamId == steamId );
	}

	static void SetPlayerGangName( PlayerData playerData, string gangName )
	{
		if ( playerData.IsValid() )
			playerData.GangName = string.IsNullOrWhiteSpace( gangName ) ? "" : gangName.Trim();
	}

	static void SendNotice( Connection target, Color color, string message )
	{
		if ( target is not null )
			Notices.SendNotice( target, "groups", color, message, 3 );
	}
}

public sealed class GangEntry
{
	public string Name { get; set; }
	public long OwnerSteamId { get; set; }
	public List<long> Members { get; set; } = new();
	public List<GangInvite> Invites { get; set; } = new();
}

public sealed class GangInvite
{
	public long TargetSteamId { get; set; }
	public long InviterSteamId { get; set; }
	public string InviterName { get; set; }
}
