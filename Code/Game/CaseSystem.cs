using Sandbox;
using System.Text.Json;

public static class CaseSystem
{
	static readonly List<CaseTicket> Cases = [];

	public static void SubmitReport( Connection reporter, string message )
	{
		if ( !Networking.IsHost || reporter is null )
			return;

		message = NormalizeMessage( message ).Truncate( 500 );
		if ( string.IsNullOrWhiteSpace( message ) )
			return;

		Cases.RemoveAll( x => x.ReporterSteamId == reporter.SteamId );
		Cases.Add( new CaseTicket( reporter.SteamId, reporter.DisplayName, message ) );
	}

	public static void CancelReport( Connection reporter )
	{
		if ( !Networking.IsHost || reporter is null )
			return;

		Cases.RemoveAll( x => x.ReporterSteamId == reporter.SteamId );
	}

	public static bool TryTakeNextCase( ChatCommandContext context )
	{
		if ( !Networking.IsHost || context?.Connection is null )
			return false;

		var ticket = Cases.FirstOrDefault( x => !x.IsActive );
		if ( ticket is null )
		{
			context.Reply( "Der er ingen cases i kø.", "CASE" );
			return true;
		}

		ticket.StaffSteamId = context.Connection.SteamId;
		ticket.StaffName = context.Connection.DisplayName;

		var reporter = FindConnection( ticket.ReporterSteamId );
		ticket.AddParticipant( Player.FindForConnection( reporter ), ticket.ReporterSteamId, ticket.ReporterName );
		var chat = Game.ActiveScene?.Get<Chat>();
		chat?.AddCaseTakenInfoTextTo( context.Connection, ticket.ReporterName, FormatSteamId( ticket.ReporterSteamId ), ticket.Message );

		if ( reporter is not null )
		{
			Game.ActiveScene?.Get<ReportQueueIndicator>()?.ShowActiveCaseTo( reporter, ticket.StaffName );
		}

		CaseControlPanel.Ensure( Game.ActiveScene )?.ShowCaseTo( context.Connection, ticket.ReporterSteamId, ticket.ReporterName, GetParticipantsJson( ticket ) );
		return true;
	}

	public static bool TryCloseActiveCase( ChatCommandContext context )
	{
		if ( !Networking.IsHost || context?.Connection is null )
			return false;

		return TryCloseActiveCase( context.Connection, context );
	}

	public static bool TryCloseActiveCase( Connection staffConnection )
	{
		if ( !Networking.IsHost || staffConnection is null )
			return false;

		return TryCloseActiveCase( staffConnection, null );
	}

	static bool TryCloseActiveCase( Connection staffConnection, ChatCommandContext context )
	{
		if ( !Networking.IsHost || staffConnection is null )
			return false;

		var ticket = Cases.FirstOrDefault( x => x.StaffSteamId == staffConnection.SteamId );
		if ( ticket is null )
		{
			context?.Reply( "Du har ikke en aktiv case.", "CASE" );
			return true;
		}

		foreach ( var participant in ticket.Participants.ToArray() )
		{
			var participantConnection = FindConnection( participant.SteamId );
			if ( participantConnection is not null )
			{
				Game.ActiveScene?.Get<ReportQueueIndicator>()?.ShowClosedCaseTo( participantConnection );
			}
		}

		var staffPlayer = Player.FindForConnection( staffConnection );
		if ( staffPlayer.IsValid() && ticket.StaffReturnTransform.HasValue )
		{
			DisableNoclip( staffPlayer );
			staffPlayer.ApplyPlayerTeleport( ticket.StaffReturnTransform.Value );
		}

		CaseControlPanel.Ensure( Game.ActiveScene )?.CloseCaseForStaff( staffConnection );

		Cases.Remove( ticket );
		return true;
	}

	public static bool TryRemoveCaseParticipant( Connection actor, string participantPlayerId )
	{
		if ( !Networking.IsHost || AdminSystem.Current?.HasAdminAccess( actor ) != true )
			return false;

		var ticket = FindActiveCaseForStaff( actor );
		if ( ticket is null )
			return false;

		var participant = ticket.Participants.FirstOrDefault( x => string.Equals( x.PlayerId, participantPlayerId, StringComparison.OrdinalIgnoreCase ) );
		if ( participant is null || participant.IsReporter )
			return false;

		ticket.Participants.Remove( participant );

		var participantConnection = FindConnection( participant.SteamId );
		if ( participantConnection is not null )
		{
			Game.ActiveScene?.Get<ReportQueueIndicator>()?.ShowClosedCaseTo( participantConnection );
		}

		CaseControlPanel.Ensure( Game.ActiveScene )?.ShowCaseTo( actor, ticket.ReporterSteamId, ticket.ReporterName, GetParticipantsJson( ticket ) );
		return true;
	}

	public static void TryAddActiveCaseParticipant( Connection staffConnection, Connection participantConnection )
	{
		if ( !Networking.IsHost || staffConnection is null || participantConnection is null )
			return;

		TryAddActiveCaseParticipant( staffConnection, Player.FindForConnection( participantConnection ) );
	}

	public static void TryAddActiveCaseParticipant( Connection staffConnection, Player participantPlayer )
	{
		if ( !Networking.IsHost || staffConnection is null || !participantPlayer.IsValid() )
			return;

		var ticket = FindActiveCaseForStaff( staffConnection );
		if ( ticket is null )
			return;

		ticket.AddParticipant( participantPlayer, (ulong)Math.Max( 0, participantPlayer.SteamId ), participantPlayer.DisplayName );

		var participantConnection = participantPlayer.Network.Owner;
		if ( participantConnection is not null )
		{
			Game.ActiveScene?.Get<ReportQueueIndicator>()?.ShowActiveCaseTo( participantConnection, ticket.StaffName );
		}

		CaseControlPanel.Ensure( Game.ActiveScene )?.ShowCaseTo( staffConnection, ticket.ReporterSteamId, ticket.ReporterName, GetParticipantsJson( ticket ) );
	}

	public static string GetCaseStackJson( Connection viewer )
	{
		if ( !Networking.IsHost || AdminSystem.Current?.HasAdminAccess( viewer ) != true )
			return "[]";

		var entries = Cases
			.Where( x => !x.IsActive )
			.Select( x => new CaseStackEntry(
				x.ReporterSteamId,
				x.ReporterName,
				x.Message,
				x.CreatedTimeText,
				x.IsActive,
				x.StaffName ?? "" ) )
			.ToArray();

		return JsonSerializer.Serialize( entries );
	}

	public static bool TryRemoveCase( Connection actor, ulong reporterSteamId )
	{
		if ( !Networking.IsHost || AdminSystem.Current?.HasAdminAccess( actor ) != true )
			return false;

		var ticket = Cases.FirstOrDefault( x => x.ReporterSteamId == reporterSteamId );
		if ( ticket is null )
			return false;

		Cases.Remove( ticket );

		var reporter = FindConnection( reporterSteamId );
		if ( reporter is not null )
		{
			Game.ActiveScene?.Get<ReportQueueIndicator>()?.ClearQueuedCaseTo( reporter );
		}

		return true;
	}

	public static bool TryGoToCaseReporter( Connection actor, ulong reporterSteamId )
	{
		if ( !Networking.IsHost || AdminSystem.Current?.HasAdminAccess( actor ) != true )
			return false;

		var ticket = Cases.FirstOrDefault( x => x.ReporterSteamId == reporterSteamId && !x.IsActive );
		if ( ticket is null )
			return false;

		var actorPlayer = Player.FindForConnection( actor );
		var reporter = FindConnection( reporterSteamId );
		var reporterPlayer = Player.FindForConnection( reporter );
		if ( !actorPlayer.IsValid() || !reporterPlayer.IsValid() )
			return false;

		ticket.StaffSteamId = actor.SteamId;
		ticket.StaffName = actor.DisplayName;
		ticket.StaffReturnTransform = actorPlayer.WorldTransform.WithScale( 1.0f );
		ticket.AddParticipant( reporterPlayer, ticket.ReporterSteamId, ticket.ReporterName );

		var chat = Game.ActiveScene?.Get<Chat>();
		chat?.AddCaseTakenInfoTextTo( actor, ticket.ReporterName, FormatSteamId( ticket.ReporterSteamId ), ticket.Message );

		actorPlayer.ApplyPlayerTeleport( GetGotoTransform( reporterPlayer ) );
		EnableNoclip( actorPlayer );
		SendCaseTeleportChat( chat, actor, reporter, ticket.ReporterName );

		Game.ActiveScene?.Get<ReportQueueIndicator>()?.ShowActiveCaseTo( reporter, ticket.StaffName );
		CaseControlPanel.Ensure( Game.ActiveScene )?.ShowCaseTo( actor, ticket.ReporterSteamId, ticket.ReporterName, GetParticipantsJson( ticket ) );

		return true;
	}

	static CaseTicket FindActiveCaseForStaff( Connection staffConnection )
	{
		return Cases.FirstOrDefault( x => x.StaffSteamId == staffConnection?.SteamId );
	}

	static string GetParticipantsJson( CaseTicket ticket )
	{
		return JsonSerializer.Serialize( ticket.Participants.Select( x => new CaseParticipantEntry( x.PlayerId, x.Name, x.IsReporter ) ).ToArray() );
	}

	static Connection FindConnection( ulong steamId )
	{
		return Connection.All.FirstOrDefault( x => x.SteamId == steamId );
	}

	static string NormalizeMessage( string value )
	{
		return string.Join( " ", (value ?? string.Empty).Trim().Split( ' ', StringSplitOptions.RemoveEmptyEntries ) );
	}

	static string FormatSteamId( ulong steamId )
	{
		const ulong steamId64Base = 76561197960265728;
		if ( steamId <= steamId64Base )
			return steamId.ToString();

		var accountId = steamId - steamId64Base;
		return $"STEAM_0:{accountId % 2}:{accountId / 2}";
	}

	static void SendCaseTeleportChat( Chat chat, Connection actor, Connection reporter, string reporterName )
	{
		if ( chat is null || actor is null )
			return;

		foreach ( var connection in Connection.All )
		{
			if ( reporter is not null && connection == reporter )
			{
				chat.AddTeleportTextTo( connection, actor.DisplayName, "teleporterede til dig." );
				continue;
			}

			if ( AdminSystem.Current?.HasAdminAccess( connection ) == true )
			{
				chat.AddTeleportTextTo( connection, actor.DisplayName, $"teleporterede til {reporterName}." );
			}
		}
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

	static void EnableNoclip( Player player )
	{
		if ( !player.IsValid() )
			return;

		var noclip = player.GetComponent<NoclipMoveMode>( true );
		if ( noclip is { Enabled: false } )
		{
			noclip.Enabled = true;
		}

		player.IsNoclipping = noclip is { Enabled: true };
	}

	static void DisableNoclip( Player player )
	{
		if ( !player.IsValid() )
			return;

		var noclip = player.GetComponent<NoclipMoveMode>( true );
		if ( noclip is { Enabled: true } )
		{
			noclip.Enabled = false;
		}

		player.IsNoclipping = false;
	}

	public sealed record CaseStackEntry(
		ulong ReporterSteamId,
		string ReporterName,
		string Message,
		string CreatedTimeText,
		bool IsActive,
		string StaffName );

	public sealed record CaseParticipantEntry( string PlayerId, string Name, bool IsReporter );

	sealed class CaseTicket
	{
		public CaseTicket( ulong reporterSteamId, string reporterName, string message )
		{
			ReporterSteamId = reporterSteamId;
			ReporterName = reporterName;
			Message = message;
			CreatedTimeText = DateTime.Now.ToString( "HH:mm:ss" );
		}

		public ulong ReporterSteamId { get; }
		public string ReporterName { get; }
		public string Message { get; }
		public string CreatedTimeText { get; }
		public ulong? StaffSteamId { get; set; }
		public string StaffName { get; set; }
		public Transform? StaffReturnTransform { get; set; }
		public List<CaseParticipant> Participants { get; } = [];
		public bool IsActive => StaffSteamId.HasValue;

		public void AddParticipant( Player player, ulong fallbackSteamId, string name )
		{
			var playerId = player.IsValid() && player.PlayerId != Guid.Empty
				? player.PlayerId.ToString()
				: $"steam:{fallbackSteamId}";

			if ( Participants.Any( x => string.Equals( x.PlayerId, playerId, StringComparison.OrdinalIgnoreCase ) ) )
				return;

			Participants.Add( new CaseParticipant( playerId, fallbackSteamId, name, fallbackSteamId == ReporterSteamId ) );
		}
	}

	sealed class CaseParticipant
	{
		public CaseParticipant( string playerId, ulong steamId, string name, bool isReporter )
		{
			PlayerId = playerId;
			SteamId = steamId;
			Name = string.IsNullOrWhiteSpace( name ) ? "Ukendt" : name;
			IsReporter = isReporter;
		}

		public string PlayerId { get; }
		public ulong SteamId { get; }
		public string Name { get; }
		public bool IsReporter { get; }
	}
}
