using Sandbox.UI;

public sealed partial class GameManager
{
	private readonly HashSet<Guid> _kickedPlayers = new();
	static readonly HashSet<SteamId> GaggedChatPlayers = new();
	static readonly Dictionary<string, Transform> TeleportReturnLocations = new();

	public static bool IsChatGagged( Connection connection )
	{
		return connection is not null && GaggedChatPlayers.Contains( connection.SteamId );
	}

	public static Connection FindPlayerWithName( string name, bool partial = true )
	{
		return Connection.All.FirstOrDefault( c =>
			partial
				? c.DisplayName.Contains( name, StringComparison.OrdinalIgnoreCase )
				: c.DisplayName.Equals( name, StringComparison.OrdinalIgnoreCase )
		);
	}

	/// <summary>
	/// Kicks a connected player with an optional reason.
	/// </summary>
	public void Kick( Connection connection, string reason = "Kicked" )
	{
		Assert.True( Networking.IsHost, "Only the host may kick players." );

		_kickedPlayers.Add( connection.Id );
		Scene.Get<Chat>()?.AddSystemText( $"{connection.DisplayName} was kicked: {reason}", "🥾" );
		connection.Kick( reason );
	}

	/// <summary>
	/// RPC to kick a player. Caller must have DarkRP admin access.
	/// </summary>
	[Rpc.Host]
	public static void RpcKickPlayer( Connection target, string reason = "Kicked" )
	{
		if ( Current is null )
			return;

		if ( AdminSystem.Current?.HasAdminAccess( Rpc.Caller ) != true )
			return;

		if ( target is null || target.IsHost || target == Rpc.Caller )
			return;

		var finalReason = string.IsNullOrWhiteSpace( reason ) ? "Kicked" : reason.Trim();
		Current.Kick( target, finalReason );
	}

	[Rpc.Host]
	public static void RpcSetPlayerVital( Connection target, string vital, int value )
	{
		if ( AdminSystem.Current?.HasAdminAccess( Rpc.Caller ) != true )
			return;

		if ( target is null )
			return;

		var player = Player.FindForConnection( target );
		if ( !player.IsValid() )
			return;

		SetPlayerVital( Rpc.Caller, player, target.DisplayName, vital, value );
	}

	[Rpc.Host]
	public static void RpcSetPlayerVitalByPlayerId( string targetPlayerId, string vital, int value )
	{
		if ( AdminSystem.Current?.HasAdminAccess( Rpc.Caller ) != true )
			return;

		var player = FindPlayerById( targetPlayerId );
		if ( !player.IsValid() )
			return;

		SetPlayerVital( Rpc.Caller, player, player.DisplayName, vital, value );
	}

	static void SetPlayerVital( Connection caller, Player player, string displayName, string vital, int value )
	{
		if ( string.Equals( vital, "hp", StringComparison.OrdinalIgnoreCase ) )
		{
			var hp = value.Clamp( 1, 100 );
			player.Health = hp;
			SendAdminTargetChat( "HP", caller, player.Network.Owner, displayName, $"satte {displayName} til {hp} hp.", $"satte dig til {hp} hp." );
			return;
		}

		if ( string.Equals( vital, "armor", StringComparison.OrdinalIgnoreCase ) )
		{
			var armor = value.Clamp( 0, 100 );
			player.Armour = armor;
			SendAdminTargetChat( "ARMOR", caller, player.Network.Owner, displayName, $"satte {displayName} til {armor} armor.", $"satte dig til {armor} armor." );
		}
	}

	[Rpc.Host]
	public static void RpcAdminChatCommand( Connection target, string command, string message, bool opposite )
	{
		if ( AdminSystem.Current?.HasAdminAccess( Rpc.Caller ) != true )
			return;

		if ( target is null )
			return;

		var chat = Game.ActiveScene?.Get<Chat>();
		command = command?.Trim().ToLowerInvariant();
		message = message?.Trim().Truncate( 300 ) ?? "";

		if ( command == "asay" )
		{
			if ( string.IsNullOrWhiteSpace( message ) )
				return;

			chat?.AddSystemTextTo( target, $"Staff til dig - {message}", "[ADMIN]" );
			return;
		}

		if ( command == "csay" )
		{
			if ( string.IsNullOrWhiteSpace( message ) )
				return;

			var player = Player.FindForConnection( target );
			var name = player.IsValid() ? player.DisplayName : target.DisplayName;
			chat?.AddSystemText( $"* {name} {message}", "*" );
			return;
		}

		if ( command == "psay" )
		{
			if ( string.IsNullOrWhiteSpace( message ) )
				return;

			chat?.AddSystemTextTo( target, $"PM from {Rpc.Caller.DisplayName}: {message}", "PM" );
			chat?.AddSystemTextTo( Rpc.Caller, $"PM to {target.DisplayName}: {message}", "PM" );
			return;
		}

		if ( command == "gag" )
		{
			if ( opposite )
			{
				GaggedChatPlayers.Remove( target.SteamId );
			}
			else
			{
				GaggedChatPlayers.Add( target.SteamId );
			}

			return;
		}

		if ( command == "mute" )
		{
			SetVoiceMutedForAll( target.SteamId, !opposite );
		}
	}

	[Rpc.Host]
	public static void RpcAdminTeleportCommand( Connection target, string command )
	{
		if ( AdminSystem.Current?.HasAdminAccess( Rpc.Caller ) != true )
			return;

		if ( target is null )
			return;

		var callerPlayer = Player.FindForConnection( Rpc.Caller );
		var targetPlayer = Player.FindForConnection( target );
		if ( !callerPlayer.IsValid() || !targetPlayer.IsValid() )
			return;

		command = command?.Trim().ToLowerInvariant();

		if ( command == "bring" )
		{
			StoreTeleportReturnLocation( GetTeleportReturnKey( target, targetPlayer ), targetPlayer );
			targetPlayer.ApplyPlayerTeleport( GetBringTransform( callerPlayer, targetPlayer ) );
			SendTeleportChat( Rpc.Caller.DisplayName, target, $"bragte {target.DisplayName}.", "bragte dig." );
			return;
		}

		if ( command == "goto" )
		{
			StoreTeleportReturnLocation( GetTeleportReturnKey( Rpc.Caller, callerPlayer ), callerPlayer );
			callerPlayer.ApplyPlayerTeleport( GetGotoTransform( targetPlayer ) );
			CaseSystem.TryAddActiveCaseParticipant( Rpc.Caller, target );
			SendTeleportChat( Rpc.Caller.DisplayName, target, $"teleporterede til {target.DisplayName}.", "teleporterede til dig." );
			return;
		}

		if ( command == "return" )
		{
			var returnKey = GetTeleportReturnKey( target, targetPlayer );
			if ( !TeleportReturnLocations.TryGetValue( returnKey, out var returnLocation ) )
			{
				Notices.SendNotice( Rpc.Caller, "block", Color.Red, $"{target.DisplayName} has no return location.", 3 );
				return;
			}

			TeleportReturnLocations.Remove( returnKey );
			targetPlayer.ApplyPlayerTeleport( returnLocation );
			SendTeleportChat( Rpc.Caller.DisplayName, target, $"returnerede {target.DisplayName}.", "returnerede dig." );
		}
	}

	[Rpc.Host]
	public static void RpcAdminTeleportCommandByPlayerId( string targetPlayerId, string command )
	{
		if ( AdminSystem.Current?.HasAdminAccess( Rpc.Caller ) != true )
			return;

		var callerPlayer = Player.FindForConnection( Rpc.Caller );
		var targetPlayer = FindPlayerById( targetPlayerId );
		if ( !callerPlayer.IsValid() || !targetPlayer.IsValid() )
			return;

		var targetConnection = targetPlayer.Network.Owner;
		var targetName = targetPlayer.DisplayName;
		var returnKey = GetTeleportReturnKey( targetConnection, targetPlayer );
		command = command?.Trim().ToLowerInvariant();

		if ( command == "bring" )
		{
			StoreTeleportReturnLocation( returnKey, targetPlayer );
			targetPlayer.ApplyPlayerTeleport( GetBringTransform( callerPlayer, targetPlayer ) );
			SendTeleportChat( Rpc.Caller.DisplayName, targetConnection, $"bragte {targetName}.", "bragte dig." );
			return;
		}

		if ( command == "goto" )
		{
			StoreTeleportReturnLocation( GetTeleportReturnKey( Rpc.Caller, callerPlayer ), callerPlayer );
			callerPlayer.ApplyPlayerTeleport( GetGotoTransform( targetPlayer ) );
			CaseSystem.TryAddActiveCaseParticipant( Rpc.Caller, targetPlayer );
			SendTeleportChat( Rpc.Caller.DisplayName, targetConnection, $"teleporterede til {targetName}.", "teleporterede til dig." );
			return;
		}

		if ( command == "return" )
		{
			if ( !TeleportReturnLocations.TryGetValue( returnKey, out var returnLocation ) )
			{
				Notices.SendNotice( Rpc.Caller, "block", Color.Red, $"{targetName} has no return location.", 3 );
				return;
			}

			TeleportReturnLocations.Remove( returnKey );
			targetPlayer.ApplyPlayerTeleport( returnLocation );
			SendTeleportChat( Rpc.Caller.DisplayName, targetConnection, $"returnerede {targetName}.", "returnerede dig." );
		}
	}

	[Rpc.Host]
	public static void RpcAdminTeleportCommandBySteamId( ulong targetSteamId, string command )
	{
		if ( AdminSystem.Current?.HasAdminAccess( Rpc.Caller ) != true )
			return;

		var targetConnection = Connection.All.FirstOrDefault( x => x.SteamId == targetSteamId );
		var targetPlayer = Player.FindForConnection( targetConnection );
		if ( !targetPlayer.IsValid() )
			return;

		RpcAdminTeleportCommandByPlayerId( targetPlayer.PlayerId.ToString(), command );
	}

	[Rpc.Host]
	public static void RpcSetPlayerVitalBySteamId( ulong targetSteamId, string vital, int value )
	{
		if ( AdminSystem.Current?.HasAdminAccess( Rpc.Caller ) != true )
			return;

		var targetConnection = Connection.All.FirstOrDefault( x => x.SteamId == targetSteamId );
		var targetPlayer = Player.FindForConnection( targetConnection );
		if ( !targetPlayer.IsValid() )
			return;

		SetPlayerVital( Rpc.Caller, targetPlayer, targetPlayer.DisplayName, vital, value );
	}

	static void SendTeleportChat( string actorName, Connection target, string publicAction, string targetAction )
	{
		var chat = Game.ActiveScene?.Get<Chat>();
		if ( chat is null )
			return;

		if ( target is null )
		{
			SendTeleportChatToAdmins( chat, actorName, publicAction );
			return;
		}

		foreach ( var connection in Connection.All )
		{
			if ( connection == target )
			{
				chat.AddTeleportTextTo( connection, actorName, targetAction );
				continue;
			}

			if ( AdminSystem.Current?.HasAdminAccess( connection ) == true )
			{
				chat.AddTeleportTextTo( connection, actorName, publicAction );
			}
		}
	}

	static void SendTeleportChatToAdmins( Chat chat, string actorName, string action )
	{
		foreach ( var connection in Connection.All )
		{
			if ( AdminSystem.Current?.HasAdminAccess( connection ) == true )
			{
				chat.AddTeleportTextTo( connection, actorName, action );
			}
		}
	}

	static void SendAdminTargetChat( string prefix, Connection actor, Connection target, string targetName, string publicAction, string targetAction )
	{
		var chat = Game.ActiveScene?.Get<Chat>();
		if ( chat is null || actor is null )
			return;

		var actorName = actor.DisplayName;

		foreach ( var connection in Connection.All )
		{
			if ( connection == target )
			{
				chat.AddAdminActionTextTo( connection, prefix, actorName, targetAction );
				continue;
			}

			if ( AdminSystem.Current?.HasAdminAccess( connection ) == true )
			{
				chat.AddAdminActionTextTo( connection, prefix, actorName, publicAction );
			}
		}
	}

	static void StoreTeleportReturnLocation( string returnKey, Player player )
	{
		if ( string.IsNullOrWhiteSpace( returnKey ) || !player.IsValid() )
			return;

		TeleportReturnLocations[returnKey] = player.WorldTransform.WithScale( 1.0f );
	}

	static string GetTeleportReturnKey( Connection connection, Player player )
	{
		if ( player.IsValid() && player.PlayerId != Guid.Empty )
			return player.PlayerId.ToString();

		return connection is null ? "" : $"connection:{connection.Id}";
	}

	static Player FindPlayerById( string playerId )
	{
		if ( !Guid.TryParse( playerId, out var id ) )
			return null;

		return Player.For( id );
	}

	static Transform GetBringTransform( Player callerPlayer, Player targetPlayer )
	{
		var forward = callerPlayer.EyeTransform.Rotation.Forward.WithZ( 0 ).Normal;
		if ( forward.IsNearlyZero() )
			forward = callerPlayer.WorldRotation.Forward.WithZ( 0 ).Normal;

		if ( forward.IsNearlyZero() )
			forward = Vector3.Forward;

		var position = callerPlayer.WorldPosition + forward * 72.0f;
		var rotation = Rotation.LookAt( -forward, Vector3.Up );
		return new Transform( position, rotation, targetPlayer.WorldScale );
	}

	static Transform GetGotoTransform( Player targetPlayer )
	{
		var forward = targetPlayer.EyeTransform.Rotation.Forward.WithZ( 0 ).Normal;
		if ( forward.IsNearlyZero() )
			forward = targetPlayer.WorldRotation.Forward.WithZ( 0 ).Normal;

		if ( forward.IsNearlyZero() )
			forward = Vector3.Forward;

		var position = targetPlayer.WorldPosition - forward * 72.0f;
		var rotation = Rotation.LookAt( forward, Vector3.Up );
		return new Transform( position, rotation, 1.0f );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void SetVoiceMutedForAll( SteamId steamId, bool muted )
	{
		SandboxVoice.SetAdminMuted( steamId, muted );
	}

	/// <summary>
	/// Kicks a player by name or Steam ID. Optionally provide a reason.
	/// Usage: kick [name|steamid] [reason]
	/// </summary>
	[ConCmd( "kick" )]
	public static void KickCommand( string target, string reason = "Kicked" )
	{
		if ( !Networking.IsHost ) return;

		if ( ulong.TryParse( target, out var steamIdValue ) )
		{
			var connection = Connection.All.FirstOrDefault( c => c.SteamId == steamIdValue );
			if ( connection is not null )
			{
				Current.Kick( connection, reason );
				Log.Info( $"Kicked {connection.DisplayName}: {reason}" );
			}
			else
			{
				Log.Warning( $"Could not find player with Steam ID '{target}'" );
			}
			return;
		}

		var conn = FindPlayerWithName( target );
		if ( conn is not null )
		{
			Current.Kick( conn, reason );
			Log.Info( $"Kicked {conn.DisplayName}: {reason}" );
		}
		else
		{
			Log.Warning( $"Could not find player '{target}'" );
		}
	}

	/// <summary>
	/// Sets a boolean convar and broadcasts the change to all players via chat.
	/// Only callable by the host.
	/// </summary>
	public static void SetConVar( string name, bool value )
	{
		if ( !Networking.IsHost ) return;

		ConsoleSystem.Run( name, value ? "true" : "false" );

		var chat = Game.ActiveScene?.Get<Chat>();
		chat?.AddSystemText( $"{name} set to {(value ? "On" : "Off")}", "⚙️" );
	}
}
