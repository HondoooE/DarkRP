using Sandbox.UI;

public sealed partial class Player
{
	public const string CivilProtectionJobDefinitionPath = "jobs/civil_protection.jobdef";
	public const string PoliceChiefJobDefinitionPath = "jobs/police_chief.jobdef";
	public const string MayorJobDefinitionPath = "jobs/mayor.jobdef";
	const float ArrestDistance = 180.0f;
	const float ArrestDuration = 45.0f;
	const float ArrestRunSpeedMultiplier = 0.45f;
	const float FineDistance = 180.0f;
	const float FineResponseDuration = 15.0f;
	public static readonly int[] FineAmounts = [1000, 5000, 10000, 15000, 20000, 25000];
	static int _nextFineId;
	float? preArrestRunSpeed;

	public bool IsWanted => PlayerData?.IsWanted == true;
	public bool IsArrested => PlayerData?.IsArrested == true;
	public string WantedReason => PlayerData?.WantedReason;
	public float ArrestTimeRemaining => PlayerData?.ArrestTimeRemaining ?? 0.0f;
	public int PendingFineId => PlayerData?.PendingFineId ?? 0;
	public int PendingFineAmount => PlayerData?.PendingFineAmount ?? 0;
	public string PendingFineIssuerName => PlayerData?.PendingFineIssuerName;
	public float PendingFineTimeRemaining => PlayerData?.PendingFineTimeRemaining ?? 0.0f;
	public bool HasPendingFine => PendingFineId > 0 && PendingFineAmount > 0 && PendingFineTimeRemaining > 0.0f;

	public bool IsCivilProtection
		=> string.Equals( JobDefinitionPath, CivilProtectionJobDefinitionPath, StringComparison.OrdinalIgnoreCase );

	public bool IsPoliceChief
		=> string.Equals( JobDefinitionPath, PoliceChiefJobDefinitionPath, StringComparison.OrdinalIgnoreCase );

	public bool IsMayor
	{
		get
		{
			var job = CurrentJobDefinition;
			return string.Equals( JobDefinitionPath, MayorJobDefinitionPath, StringComparison.OrdinalIgnoreCase )
				|| string.Equals( job?.ResourcePath, MayorJobDefinitionPath, StringComparison.OrdinalIgnoreCase )
				|| string.Equals( job?.Command, "/mayor", StringComparison.OrdinalIgnoreCase )
				|| string.Equals( job?.Title, "Mayor", StringComparison.OrdinalIgnoreCase )
				|| string.Equals( JobTitle, "Mayor", StringComparison.OrdinalIgnoreCase );
		}
	}

	public bool CanArrestPlayers => IsCivilProtection || IsPoliceChief;
	public bool CanFinePlayers => CanArrestPlayers;
	public bool CanIssueWantedStatus => CanArrestPlayers || IsMayor;
	public bool CanGiveWeaponLicense => IsMayor;

	[Property, Sync( SyncFlags.FromHost )]
	public bool HasWeaponLicense { get; private set; }

	[Rpc.Host]
	public void RequestGiveWeaponLicense( Guid playerId )
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		var target = Player.For( playerId );
		TryGiveWeaponLicense( target );
	}

	[Rpc.Host]
	public void RequestRevokeWeaponLicense( Guid playerId )
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		var target = Player.For( playerId );
		TryRevokeWeaponLicense( target );
	}

	public bool TryGiveWeaponLicense( Player target )
	{
		if ( !Networking.IsHost || !CanGiveWeaponLicense )
			return false;

		if ( !target.IsValid() || target == this || !target.PlayerData.IsValid() )
		{
			if ( Network.Owner is { } invalidActorConnection )
			{
				Notices.SendNotice( invalidActorConnection, "block", Color.Red, "Choose another player to license.", 3 );
			}
			return false;
		}

		if ( target.HasWeaponLicense )
		{
			if ( Network.Owner is { } duplicateActorConnection )
			{
				Notices.SendNotice( duplicateActorConnection, "badge", Color.Yellow, $"{target.DisplayName} already has a weapon license.", 3 );
			}
			return false;
		}

		target.HasWeaponLicense = true;

		if ( target.Network.Owner is { } targetConnection )
		{
			Notices.SendNotice( targetConnection, "badge", Color.Green, "You were given a weapon license.", 4 );
		}

		if ( Network.Owner is { } actorConnection )
		{
			Notices.SendNotice( actorConnection, "badge", Color.Green, $"Gave {target.DisplayName} a weapon license.", 3 );
		}

		Scene.Get<Chat>()?.AddSystemText( $"{target.DisplayName} was given a weapon license by {DisplayName}.", "badge" );
		return true;
	}

	public bool TryRevokeWeaponLicense( Player target )
	{
		if ( !Networking.IsHost || !CanGiveWeaponLicense )
			return false;

		if ( !target.IsValid() || target == this || !target.PlayerData.IsValid() )
		{
			if ( Network.Owner is { } invalidActorConnection )
			{
				Notices.SendNotice( invalidActorConnection, "block", Color.Red, "Choose another player to revoke a license from.", 3 );
			}
			return false;
		}

		if ( !target.HasWeaponLicense )
		{
			if ( Network.Owner is { } missingActorConnection )
			{
				Notices.SendNotice( missingActorConnection, "badge", Color.Yellow, $"{target.DisplayName} does not have a weapon license.", 3 );
			}
			return false;
		}

		target.HasWeaponLicense = false;

		if ( target.Network.Owner is { } targetConnection )
		{
			Notices.SendNotice( targetConnection, "badge", Color.Orange, "Your weapon license was revoked.", 4 );
		}

		if ( Network.Owner is { } actorConnection )
		{
			Notices.SendNotice( actorConnection, "badge", Color.Green, $"Revoked {target.DisplayName}'s weapon license.", 3 );
		}

		Scene.Get<Chat>()?.AddSystemText( $"{target.DisplayName}'s weapon license was revoked by {DisplayName}.", "badge" );
		return true;
	}

	[Rpc.Host]
	public void RequestFinePlayer( Guid playerId, int amount )
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		var target = Player.For( playerId );
		TryOfferFinePlayer( target, amount );
	}

	[Rpc.Host]
	public void RequestRespondToFine( int fineId, bool pay )
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		RespondToFine( fineId, pay );
	}

	public bool TryFinePlayer( Player target, int amount )
	{
		if ( !Networking.IsHost || !CanFinePlayers )
			return false;

		if ( !FineAmounts.Contains( amount ) )
		{
			if ( Network.Owner is { } invalidAmountConnection )
			{
				Notices.SendNotice( invalidAmountConnection, "block", Color.Red, "Choose a valid fine amount.", 3 );
			}
			return false;
		}

		if ( !target.IsValid() || target == this || !target.PlayerData.IsValid() )
		{
			if ( Network.Owner is { } invalidTargetConnection )
			{
				Notices.SendNotice( invalidTargetConnection, "block", Color.Red, "Choose another player to fine.", 3 );
			}
			return false;
		}

		if ( WorldPosition.Distance( target.WorldPosition ) > FineDistance )
		{
			if ( Network.Owner is { } distanceConnection )
			{
				Notices.SendNotice( distanceConnection, "block", Color.Red, "Gå tættere på spilleren.", 3 );
			}
			return false;
		}

		if ( !target.TryTakeMoney( amount ) )
		{
			if ( Network.Owner is { } actorConnection )
			{
				Notices.SendNotice( actorConnection, "block", Color.Red, $"{target.DisplayName} Har ikke råd til bøden på {amount:n0} DKK.", 3 );
			}
			return false;
		}

		if ( target.Network.Owner is { } targetConnection )
		{
			Notices.SendNotice( targetConnection, "gavel", Color.Orange, $"Du har fået en bøde på {amount:n0} DKK af {DisplayName}.", 4 );
		}

		if ( Network.Owner is { } officerConnection )
		{
			Notices.SendNotice( officerConnection, "gavel", Color.Green, $"Bødet på {amount:n0} DKK blev givet til {target.DisplayName}.", 3 );
		}

		Scene.Get<Chat>()?.AddSystemText( $"{target.DisplayName} Fik en bøde på {amount:n0} DKK af {DisplayName}.", "gavel" );
		return true;
	}

	public bool TryOfferFinePlayer( Player target, int amount )
	{
		if ( !Networking.IsHost || !CanFinePlayers )
			return false;

		if ( !FineAmounts.Contains( amount ) )
		{
			if ( Network.Owner is { } invalidAmountConnection )
			{
				Notices.SendNotice( invalidAmountConnection, "block", Color.Red, "Choose a valid fine amount.", 3 );
			}
			return false;
		}

		if ( !target.IsValid() || target == this || !target.PlayerData.IsValid() )
		{
			if ( Network.Owner is { } invalidTargetConnection )
			{
				Notices.SendNotice( invalidTargetConnection, "block", Color.Red, "Choose another player to fine.", 3 );
			}
			return false;
		}

		if ( WorldPosition.Distance( target.WorldPosition ) > FineDistance )
		{
			if ( Network.Owner is { } distanceConnection )
			{
				Notices.SendNotice( distanceConnection, "block", Color.Red, "Gå tættere på spilleren.", 3 );
			}
			return false;
		}

		return IssueFineOffer( target, amount, this );
	}

	public bool IssueFineOffer( Player target, int amount, Player issuer, bool allowSelf = false )
	{
		if ( !Networking.IsHost )
			return false;

		if ( amount <= 0 )
		{
			if ( issuer?.Network.Owner is { } invalidAmountConnection )
			{
				Notices.SendNotice( invalidAmountConnection, "block", Color.Red, "Choose a valid fine amount.", 3 );
			}
			return false;
		}

		if ( !target.IsValid() || !target.PlayerData.IsValid() || (!allowSelf && target == issuer) )
		{
			if ( issuer?.Network.Owner is { } invalidTargetConnection )
			{
				Notices.SendNotice( invalidTargetConnection, "block", Color.Red, "Choose another player to fine.", 3 );
			}
			return false;
		}

		if ( target.HasPendingFine )
		{
			if ( issuer?.Network.Owner is { } pendingConnection )
			{
				Notices.SendNotice( pendingConnection, "block", Color.Orange, $"{target.DisplayName} already has a pending fine.", 3 );
			}
			return false;
		}

		target.PlayerData.PendingFineId = ++_nextFineId;
		target.PlayerData.PendingFineAmount = amount;
		target.PlayerData.PendingFineIssuerName = issuer?.DisplayName ?? "Politiet";
		target.PlayerData.PendingFineIssuerId = issuer?.PlayerId ?? Guid.Empty;
		target.PlayerData.PendingFineTimeRemaining = FineResponseDuration;

		if ( target.Network.Owner is { } targetConnection )
		{
			Notices.SendNotice( targetConnection, "gavel", Color.Orange, $"Du har modtaget en bøde på {amount:n0} kr.", 3 );
		}

		if ( issuer?.Network.Owner is { } officerConnection )
		{
			Notices.SendNotice( officerConnection, "gavel", Color.Green, $"Sendte en bøde på {amount:n0} kr. til {target.DisplayName}.", 3 );
		}

		return true;
	}

	public void RespondToFine( int fineId, bool pay )
	{
		if ( !Networking.IsHost || !PlayerData.IsValid() || PendingFineId != fineId )
			return;

		var amount = PendingFineAmount;
		var issuer = Player.For( PlayerData.PendingFineIssuerId );
		var issuerName = PendingFineIssuerName;

		if ( !pay )
		{
			ClearPendingFine();
			NotifyFineDeclined( issuer, issuerName, amount, false );
			return;
		}

		if ( !TryTakeMoney( amount ) )
		{
			ClearPendingFine();

			if ( Network.Owner is { } targetConnection )
			{
				Notices.SendNotice( targetConnection, "block", Color.Red, $"Du har ikke råd til bøden på {amount:n0} kr.", 3 );
			}

			NotifyFineDeclined( issuer, issuerName, amount, false );
			return;
		}

		ClearPendingFine();
		RoleplayLogSystem.AddFineResult( issuer, this, amount, "Betalt" );

		if ( Network.Owner is { } paidConnection )
		{
			Notices.SendNotice( paidConnection, "gavel", Color.Green, $"Du betalte bøden på {amount:n0} kr.", 3 );
		}

		if ( issuer?.Network.Owner is { } issuerConnection )
		{
			Notices.SendNotice( issuerConnection, "gavel", Color.Green, $"{DisplayName} betalte bøden på {amount:n0} kr.", 3 );
		}

		Scene.Get<Chat>()?.AddSystemText( $"{DisplayName} betalte en bøde på {amount:n0} kr. til {issuerName ?? "politiet"}.", "gavel" );
	}

	public void ExpirePendingFine()
	{
		if ( !Networking.IsHost || !PlayerData.IsValid() || PendingFineId <= 0 )
			return;

		var amount = PendingFineAmount;
		var issuer = Player.For( PlayerData.PendingFineIssuerId );
		var issuerName = PendingFineIssuerName;
		ClearPendingFine();
		NotifyFineDeclined( issuer, issuerName, amount, true );
	}

	void NotifyFineDeclined( Player issuer, string issuerName, int amount, bool timedOut )
	{
		if ( Network.Owner is { } targetConnection )
		{
			var message = timedOut
				? $"Bøden på {amount:n0} kr. udløb."
				: $"Du afviste bøden på {amount:n0} kr.";
			Notices.SendNotice( targetConnection, "block", Color.Orange, message, 3 );
		}

		if ( issuer?.Network.Owner is { } issuerConnection )
		{
			var message = timedOut
				? $"{DisplayName} svarede ikke på bøden på {amount:n0} kr."
				: $"{DisplayName} afviste bøden på {amount:n0} kr.";
			Notices.SendNotice( issuerConnection, "block", Color.Orange, message, 3 );
		}

		Scene.Get<Chat>()?.AddSystemText( $"{DisplayName} afviste en bøde på {amount:n0} kr. fra {issuerName ?? "politiet"}.", "gavel" );
		RoleplayLogSystem.AddFineResult( issuer, this, amount, timedOut ? "Timed out" : "Afvist" );
	}

	void ClearPendingFine()
	{
		if ( !Networking.IsHost || !PlayerData.IsValid() )
			return;

		PlayerData.PendingFineId = 0;
		PlayerData.PendingFineAmount = 0;
		PlayerData.PendingFineIssuerName = null;
		PlayerData.PendingFineIssuerId = Guid.Empty;
		PlayerData.PendingFineTimeRemaining = 0.0f;
	}

	[Rpc.Host]
	public void RequestSetWantedStatus( Guid playerId, string reason, bool wanted )
	{
		if ( Rpc.Caller != Network.Owner || !CanIssueWantedStatus )
			return;

		var target = Player.For( playerId );
		if ( !target.IsValid() || target == this || !target.PlayerData.IsValid() )
			return;

		if ( wanted )
		{
			reason = reason?.Trim();
			if ( string.IsNullOrWhiteSpace( reason ) )
			{
				Notices.SendNotice( Network.Owner, "block", Color.Red, "Provide a wanted reason.", 3 );
				return;
			}

			target.SetWanted( reason, this );
			return;
		}

		target.ClearWanted( this );
	}

	[Rpc.Host]
	public void RequestArrestPlayer( Guid playerId )
	{
		if ( Rpc.Caller != Network.Owner || !CanArrestPlayers )
			return;

		var target = Player.For( playerId );
		if ( !target.IsValid() || target == this || !target.PlayerData.IsValid() )
			return;

		if ( target.IsArrested )
		{
			Notices.SendNotice( Network.Owner, "block", Color.Red, "Target is already arrested.", 3 );
			return;
		}

		if ( WorldPosition.Distance( target.WorldPosition ) > ArrestDistance )
		{
			Notices.SendNotice( Network.Owner, "block", Color.Red, "Get closer to arrest that player.", 3 );
			return;
		}

		target.BeginArrest( this );
	}

	[Rpc.Host]
	public void RequestReleaseArrestPlayer( Guid playerId )
	{
		if ( Rpc.Caller != Network.Owner || !CanArrestPlayers )
			return;

		var target = Player.For( playerId );
		if ( !target.IsValid() || target == this || !target.PlayerData.IsValid() )
			return;

		if ( !target.IsArrested )
		{
			Notices.SendNotice( Network.Owner, "block", Color.Red, "Target is not arrested.", 3 );
			return;
		}

		if ( WorldPosition.Distance( target.WorldPosition ) > ArrestDistance )
		{
			Notices.SendNotice( Network.Owner, "block", Color.Red, "Get closer to release that player.", 3 );
			return;
		}

		target.ReleaseFromArrest( this );

		if ( Network.Owner is { } actorConnection )
		{
			Notices.SendNotice( actorConnection, "check_circle", Color.Green, $"Released {target.DisplayName} from arrest.", 3 );
		}
	}

	[Rpc.Host]
	public void RequestDebugArrestSelf()
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		if ( !PlayerData.IsValid() )
			return;

		if ( IsArrested )
		{
			ReleaseFromArrest();
			return;
		}

		BeginArrest( this );
	}

	[ConCmd( "darkrp.debug.arrestself", ConVarFlags.Cheat )]
	public static void DebugArrestSelfCommand()
	{
		var player = FindLocalPlayer();
		if ( !player.IsValid() )
			return;

		player.RequestDebugArrestSelf();
	}

	[Rpc.Host]
	public void RequestDebugTestFine( int amount )
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		if ( !PlayerData.IsValid() )
			return;

		IssueFineOffer( this, Math.Max( 1, amount ), this, true );
	}

	[ConCmd( "darkrp.debug.testfine" )]
	public static void DebugTestFineCommand( int amount = 3500 )
	{
		var player = FindLocalPlayer();
		if ( !player.IsValid() )
			return;

		player.RequestDebugTestFine( amount );
	}

	public void SetWanted( string reason, Player actor )
	{
		if ( !Networking.IsHost || !PlayerData.IsValid() )
			return;

		PlayerData.IsWanted = true;
		PlayerData.WantedReason = reason?.Trim();
		GameObject.Tags.Add( "wanted" );

		if ( Network.Owner is { } targetConnection )
		{
			Notices.SendNotice( targetConnection, "warning", Color.Orange, $"You are wanted: {PlayerData.WantedReason}", 4 );
		}

		if ( actor?.Network.Owner is { } actorConnection )
		{
			Notices.SendNotice( actorConnection, "gavel", Color.Green, $"{DisplayName} is now wanted.", 3 );
		}

		Scene.Get<Chat>()?.AddSystemText( $"{DisplayName} is now wanted: {PlayerData.WantedReason}", "🚨" );
		RoleplayLogSystem.Add( "warrants", actor, this, "Wanted", PlayerData.WantedReason, null );
	}

	public void ClearWanted( Player actor )
	{
		if ( !Networking.IsHost || !PlayerData.IsValid() || !PlayerData.IsWanted )
			return;

		PlayerData.IsWanted = false;
		PlayerData.WantedReason = null;
		GameObject.Tags.Remove( "wanted" );

		if ( Network.Owner is { } targetConnection )
		{
			Notices.SendNotice( targetConnection, "check_circle", Color.Green, "You are no longer wanted.", 3 );
		}

		if ( actor?.Network.Owner is { } actorConnection )
		{
			Notices.SendNotice( actorConnection, "check_circle", Color.Green, $"Cleared wanted status for {DisplayName}.", 3 );
		}

		RoleplayLogSystem.Add( "unwarranted", actor, this, "Unwanted", "Wanted status cleared", null );
	}

	public void BeginArrest( Player officer )
	{
		if ( !Networking.IsHost || !PlayerData.IsValid() || IsArrested )
			return;

		var arrestReason = WantedReason;
		var wasWanted = IsWanted;
		PlayerData.IsArrested = true;
		PlayerData.ArrestTimeRemaining = ArrestDuration;
		PlayerData.IsWanted = false;
		PlayerData.WantedReason = null;
		GameObject.Tags.Remove( "wanted" );

		var inventory = GetComponent<PlayerInventory>();
		var activeWeaponName = GetActiveArrestWeaponName( inventory );
		var roleplayInventory = FormatRoleplayInventoryForLog();
		RoleplayLogSystem.Add( "arrests", officer, this, "Arrested", string.IsNullOrWhiteSpace( arrestReason ) ? "-" : arrestReason, activeWeaponName,
		[
			new( "I Handling", "No" ),
			new( "Efters\u00f8gt", wasWanted && !string.IsNullOrWhiteSpace( arrestReason ) ? arrestReason : "-" ),
			new( "\u00c5rsag", "-" ),
			new( "Weapons", activeWeaponName ),
			new( "Inventory", roleplayInventory )
		] );

		ApplyPrisonerClothingForCurrentArrest();
		if ( inventory.IsValid() )
		{
			foreach ( var weapon in inventory.Weapons.ToArray() )
			{
				if ( !weapon.IsValid() || weapon.IsJobLocked )
					continue;

				inventory.Remove( weapon );
			}

			inventory.SwitchWeapon( null, true );
		}

		if ( TryFindArrestLocation( out var arrestLocation ) )
		{
			ApplyPlayerTeleport( arrestLocation );

			if ( officer?.Network.Owner is { } officerSuccessConnection )
			{
				Notices.SendNotice( officerSuccessConnection, "check_circle", Color.Green, $"Moved {DisplayName} to a jail cell marker.", 3 );
			}
		}
		else if ( officer?.Network.Owner is { } officerNoticeConnection )
		{
			Notices.SendNotice( officerNoticeConnection, "block", Color.Orange, "No JailCellMarker found. Player was arrested in place.", 4 );
		}

		if ( Network.Owner is { } targetConnection )
		{
			Notices.SendNotice( targetConnection, "gavel", Color.Orange, $"You were arrested for {ArrestDuration:0} seconds.", 4 );
		}

		if ( officer?.Network.Owner is { } officerConnection )
		{
			Notices.SendNotice( officerConnection, "gavel", Color.Green, $"Arrested {DisplayName}.", 3 );
		}

		Scene.Get<Chat>()?.AddSystemText( $"{DisplayName} was arrested by {officer?.DisplayName ?? "the law"}.", "⛓" );
	}

	static string GetActiveArrestWeaponName( PlayerInventory inventory )
	{
		var weapon = inventory?.ActiveWeapon;
		if ( !weapon.IsValid() || weapon.IsJobLocked )
			return "";

		return string.IsNullOrWhiteSpace( weapon.DisplayName ) ? weapon.GameObject.Name : weapon.DisplayName;
	}

	string FormatRoleplayInventoryForLog()
	{
		var inventory = GetComponent<RoleplayInventory>();
		if ( !inventory.IsValid() || inventory.Entries.Count == 0 )
			return "-";

		return string.Join( ", ", inventory.Entries
			.Select( entry => entry.Amount > 1 ? $"{entry.DisplayName} x{entry.Amount}" : entry.DisplayName )
			.Where( value => !string.IsNullOrWhiteSpace( value ) ) );
	}

	async void ApplyPrisonerClothingForCurrentArrest()
	{
		await ApplyPrisonerClothingAsync();

		if ( !IsArrested )
		{
			await RestoreJobClothingAsync();
		}
	}

	public void ReleaseFromArrest( Player officer = null )
	{
		if ( !Networking.IsHost || !PlayerData.IsValid() || !PlayerData.IsArrested )
			return;

		PlayerData.IsArrested = false;
		PlayerData.ArrestTimeRemaining = 0.0f;

		_ = RestoreJobClothingAsync();

		if ( preArrestRunSpeed.HasValue && Controller.IsValid() )
		{
			Controller.RunSpeed = preArrestRunSpeed.Value;
		}

		preArrestRunSpeed = null;

		var releaseLocation = GameManager.Current?.FindSpawnLocation().WithScale( 1.0f ) ?? WorldTransform.WithScale( 1.0f );
		ApplyPlayerTeleport( releaseLocation );

		if ( Network.Owner is { } targetConnection )
		{
			Notices.SendNotice( targetConnection, "check_circle", Color.Green, "You have been released from arrest.", 3 );
		}

		RoleplayLogSystem.Add( "arrests", officer, this, "Released", "Released from arrest", null );
	}

	bool TryFindArrestLocation( out Transform arrestLocation )
	{
		arrestLocation = WorldTransform;

		var jailCells = Scene.GetAllComponents<JailCellMarker>()
			.Where( x => x.IsValid() && x.Enabled && x.EnabledForArrests && x.GameObject.IsValid() )
			.ToArray();

		if ( jailCells.Length == 0 )
			return false;

		arrestLocation = Random.Shared.FromArray( jailCells ).GetCellTransform().WithScale( 1.0f );
		return true;
	}

	public async void ApplyPlayerTeleport( Transform targetLocation )
	{
		if ( !Networking.IsHost || !GameObject.IsValid() )
			return;

		var eyeAngles = targetLocation.Rotation.Angles();

		for ( var i = 0; i < 4; i++ )
		{
			if ( !GameObject.IsValid() )
				return;

			WorldPosition = targetLocation.Position;
			WorldRotation = targetLocation.Rotation;
			GameObject.Transform.ClearInterpolation();

			if ( Controller.IsValid() )
			{
				Controller.EyeAngles = eyeAngles;
				if ( Controller.Body.IsValid() )
				{
					Controller.Body.Velocity = Vector3.Zero;
				}
			}

			ForceTeleportOwner( targetLocation.Position, eyeAngles );

			if ( i < 3 )
				await Task.Delay( 50 );
		}
	}

	[Rpc.Owner( NetFlags.HostOnly | NetFlags.Reliable )]
	void ForceTeleportOwner( Vector3 position, Angles eyeAngles )
	{
		if ( !GameObject.IsValid() )
			return;

		WorldPosition = position;
		WorldRotation = Rotation.From( eyeAngles );
		GameObject.Transform.ClearInterpolation();

		if ( Controller.IsValid() )
		{
			Controller.EyeAngles = eyeAngles;
			if ( Controller.Body.IsValid() )
			{
				Controller.Body.Velocity = Vector3.Zero;
			}
		}
	}

	bool HandleArrestControl()
	{
		if ( !IsArrested )
		{
			if ( preArrestRunSpeed.HasValue && Controller.IsValid() )
			{
				Controller.RunSpeed = preArrestRunSpeed.Value;
			}

			preArrestRunSpeed = null;
			return false;
		}

		if ( Controller.IsValid() )
		{
			preArrestRunSpeed ??= Controller.RunSpeed;
			Controller.RunSpeed = preArrestRunSpeed.Value * ArrestRunSpeedMultiplier;
			if ( Controller.Body.IsValid() )
			{
				Controller.Body.Velocity = Controller.Body.Velocity.ClampLength( Controller.RunSpeed );
			}
		}

		Controller.UseInputControls = true;
		GetComponent<PlayerInventory>()?.SwitchWeapon( null, true );
		return false;
	}
}
