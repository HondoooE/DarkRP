using Sandbox.Driving;
using Sandbox.UI;

public sealed partial class Player
{
	const float DoorCommandTraceDistance = 85.0f;
	const float DoorInteractionDistance = 45.0f;
	const float PressableTraceRadius = 8.0f;
	const float DoorPurchaseHoldDuration = 1.0f;
	const float DoorLockpickHoldDuration = 8.0f;
	const float DoorLockpickAttemptSoundInterval = 2.0f;
	const string DoorLockpickAttemptSoundEvent = "weapons/crowbar/sounds/crowbar.hit.sound";

	RoleplayDoor _doorPurchaseTarget;
	TimeSince _doorPurchaseHoldElapsed;
	bool _isDoorPurchaseHolding;
	bool _hasTriggeredDoorPurchase;
	float _doorPurchaseHoldProgress;
	RoleplayDoor _doorLockpickTarget;
	TimeSince _doorLockpickHoldElapsed;
	bool _isDoorLockpickHolding;
	bool _hasTriggeredDoorLockpick;
	float _doorLockpickHoldProgress;
	TimeSince _timeSinceDoorLockpickAttemptSound;
	RoleplayDoor _doorLockpickBypass;
	TimeSince _doorLockpickBypassTime;

	public bool IsDoorPurchaseHolding => _isDoorPurchaseHolding;
	public float DoorPurchaseHoldProgress => _isDoorPurchaseHolding ? _doorPurchaseHoldProgress : 0.0f;
	public RoleplayDoor DoorPurchaseTarget => _doorPurchaseTarget;
	public bool IsDoorLockpickHolding => _isDoorLockpickHolding;
	public float DoorLockpickHoldProgress => _isDoorLockpickHolding ? _doorLockpickHoldProgress : 0.0f;
	public RoleplayDoor DoorLockpickTarget => _doorLockpickTarget;

	public float GetDoorPurchaseProgress( RoleplayDoor roleplayDoor )
	{
		if ( !_isDoorPurchaseHolding || !roleplayDoor.IsValid() || _doorPurchaseTarget != roleplayDoor )
			return 0.0f;

		return _doorPurchaseHoldProgress;
	}

	public float GetDoorLockpickProgress( RoleplayDoor roleplayDoor )
	{
		if ( !_isDoorLockpickHolding || !roleplayDoor.IsValid() || _doorLockpickTarget != roleplayDoor )
			return 0.0f;

		return _doorLockpickHoldProgress;
	}

	public void SetDoorLockpickBypass( RoleplayDoor roleplayDoor )
	{
		_doorLockpickBypass = roleplayDoor;
		_doorLockpickBypassTime = 0.1f;
	}

	public bool HasDoorLockpickBypass( RoleplayDoor roleplayDoor )
	{
		if ( !roleplayDoor.IsValid() || _doorLockpickBypass != roleplayDoor )
			return false;

		return _doorLockpickBypassTime > 0.0f;
	}

	void HandleDoorUseInput()
	{
		if ( !IsLocalPlayer || !Input.Pressed( "use" ) )
			return;

		if ( Sandbox.Driving.Car.TryGetSeatedCar( Controller, out _, out _ ) )
		{
			RequestUseCurrentVehicle();
			Input.Clear( "use" );
			return;
		}

		if ( TryGetCurrentVehicleSeat( out var seat ) )
		{
			RequestLeaveCurrentVehicleSeat();
			Log.Info( $"[VehicleSeatDebug] Local player appears seated in {seat.GameObject.Name}; use was consumed for exit." );
			if ( !Networking.IsHost )
			{
				Log.Info( $"[VehicleSeatDebug] Client clearing local-only seat state for {DisplayName} in {seat.GameObject.Name}." );
				seat.ForceLocalClientLeave( this );
			}

			Input.Clear( "use" );
			return;
		}

		if ( !TryGetLookedRoleplayDoor( out var roleplayDoor ) )
		{
			if ( TryGetLookedVehicle( out var vehicle ) && vehicle is Sandbox.Driving.Car )
			{
				Log.Info( $"[VehicleSeatDebug] Local found vehicle {vehicle.GameObject.Name}; requesting vehicle use." );
				RequestUseLookedVehicle();
				Input.Clear( "use" );
				return;
			}

			if ( TryGetLookedPressable( out var pressable ) )
			{
				Log.Info( $"[PressableDebug] Local found pressable {GetPressableDebugName( pressable )}; requesting server press." );
				if ( Networking.IsHost && TryUseLocalSeatPressable( pressable ) )
				{
					Input.Clear( "use" );
					return;
				}

				ConsoleSystem.Run( "rp_press_use" );
				Input.Clear( "use" );
			}
			else
			{
				Log.Info( $"[PressableDebug] Local found no pressable for {DisplayName}." );
			}

			return;
		}

		if ( roleplayDoor.CanBePurchased )
			return;

		RequestUseLookedDoor();
		Input.Clear( "use" );
	}

	public IPressable.Tooltip GetLookedPressableTooltip()
	{
		if ( Sandbox.Driving.Car.TryGetSeatedCar( Controller, out _, out _ ) )
			return default;

		if ( TryGetLookedRoleplayDoor( out var roleplayDoor ) && roleplayDoor.Door.IsValid() )
			return roleplayDoor.BuildTooltip( this, roleplayDoor.Door.State );

		if ( TryGetLookedVehicle( out var vehicle ) && vehicle is Sandbox.Driving.Car )
			return new IPressable.Tooltip( "Vehicle", "directions_car", "Enter" );

		if ( !TryGetLookedPressableForTooltip( out var pressable ) )
			return Controller.Tooltips.FirstOrDefault( CanUseFallbackTooltip );

		var e = new IPressable.Event { Source = Controller };
		var tooltip = pressable.GetTooltip( e );
		return tooltip?.Enabled == true ? tooltip.Value : default;
	}

	bool CanUseFallbackTooltip( IPressable.Tooltip tooltip )
	{
		if ( !HasTooltipContent( tooltip ) )
			return false;

		if ( tooltip.Pressable is CarPressTarget )
			return TryGetLookedVehicle( out _ );

		if ( IsDoorTooltip( tooltip ) )
			return TryGetLookedRoleplayDoor( out _ );

		if ( tooltip.Pressable is Component.IPressable pressable )
			return CanInteractWithPressable( pressable );

		return true;
	}

	static bool IsDoorTooltip( IPressable.Tooltip tooltip )
	{
		if ( tooltip.Pressable is Facepunch.Door )
			return true;

		var gameObject = GetPressableGameObject( tooltip.Pressable as Component.IPressable );
		return gameObject.IsValid() && FindRoleplayDoor( gameObject ).IsValid();
	}

	static bool HasTooltipContent( IPressable.Tooltip tooltip )
	{
		return tooltip.Enabled
			&& (!string.IsNullOrWhiteSpace( tooltip.Title )
				|| !string.IsNullOrWhiteSpace( tooltip.Icon )
				|| !string.IsNullOrWhiteSpace( tooltip.Description ));
	}

	bool TryUseLocalSeatPressable( Component.IPressable pressable )
	{
		if ( pressable is not BaseChair && pressable is not CarPressTarget )
			return false;

		var e = new IPressable.Event { Source = Controller };
		if ( !pressable.CanPress( e ) )
		{
			if ( pressable is CarPressTarget )
			{
				Log.Warning( $"[PressableDebug] Local CarPressTarget CanPress failed for {DisplayName}; attempting Press anyway -> {GetPressableDebugName( pressable )}." );
				pressable.Press( e );
				return true;
			}

			Log.Warning( $"[PressableDebug] Local seat pressable CanPress failed for {DisplayName} -> {GetPressableDebugName( pressable )}." );
			return true;
		}

		Log.Info( $"[PressableDebug] Local pressing seat pressable directly for {DisplayName} -> {GetPressableDebugName( pressable )}." );
		pressable.Press( e );
		return true;
	}

	[ConCmd( "rp_door_buy", ConVarFlags.Server, Help = "Buy the roleplay door you are looking at." )]
	public static void BuyLookedDoorCommand( Connection source )
	{
		var player = FindForConnection( source );
		player?.TryBuyLookedDoor();
	}

	[ConCmd( "rp_door_lock", ConVarFlags.Server, Help = "Lock the roleplay door you own and are looking at." )]
	public static void LockLookedDoorCommand( Connection source )
	{
		var player = FindForConnection( source );
		player?.TrySetLookedDoorLockState( true );
	}

	[ConCmd( "rp_door_unlock", ConVarFlags.Server, Help = "Unlock the roleplay door you own and are looking at." )]
	public static void UnlockLookedDoorCommand( Connection source )
	{
		var player = FindForConnection( source );
		player?.TrySetLookedDoorLockState( false );
	}

	[ConCmd( "rp_door_toggle_lock", ConVarFlags.Server, Help = "Toggle lock state on the roleplay door you own and are looking at." )]
	public static void ToggleLookedDoorLockCommand( Connection source )
	{
		var player = FindForConnection( source );
		player?.TryToggleLookedDoorLock();
	}

	[ConCmd( "rp_door_sell", ConVarFlags.Server, Help = "Sell the roleplay door you own and are looking at." )]
	public static void SellLookedDoorCommand( Connection source )
	{
		var player = FindForConnection( source );
		player?.TrySellLookedDoor();
	}

	[ConCmd( "rp_door_lockpick", ConVarFlags.Server, Help = "Lockpick the roleplay door you are looking at." )]
	public static void LockpickLookedDoorCommand( Connection source )
	{
		var player = FindForConnection( source );
		player?.TryLockpickLookedDoor();
	}

	[ConCmd( "rp_press_use", ConVarFlags.Server, Help = "Use the pressable object you are looking at." )]
	public static void UseLookedPressableCommand( Connection source )
	{
		var player = FindForConnection( source );
		if ( !player.IsValid() )
		{
			Log.Warning( $"[PressableDebug] rp_press_use rejected: no player for {source?.DisplayName ?? "null"}." );
			return;
		}

		if ( !player.TryGetLookedPressable( out var pressable ) )
		{
			Log.Warning( $"[PressableDebug] rp_press_use found no pressable for {player.DisplayName}." );
			return;
		}

		Log.Info( $"[PressableDebug] rp_press_use found {GetPressableDebugName( pressable )} for {player.DisplayName}." );
		player.TryUsePressable( pressable );
	}

	void HandleDoorPurchaseInput()
	{
		if ( !IsLocalPlayer )
			return;

		if ( !TryGetLookedRoleplayDoor( out var roleplayDoor ) || !roleplayDoor.CanBePurchased )
		{
			ResetDoorPurchaseHold();
			return;
		}

		if ( !Input.Down( "use" ) )
		{
			if ( _isDoorPurchaseHolding && _doorPurchaseTarget == roleplayDoor && !_hasTriggeredDoorPurchase )
			{
				RequestUseLookedDoor();
				Input.Clear( "use" );
			}

			ResetDoorPurchaseHold();
			return;
		}

		if ( _doorPurchaseTarget != roleplayDoor )
		{
			StartDoorPurchaseHold( roleplayDoor );
		}

		_isDoorPurchaseHolding = true;
		Input.Clear( "use" );

		if ( _hasTriggeredDoorPurchase )
		{
			_doorPurchaseHoldProgress = 1.0f;
			return;
		}

		_doorPurchaseHoldProgress = Math.Clamp( _doorPurchaseHoldElapsed.Relative / DoorPurchaseHoldDuration, 0.0f, 1.0f );

		if ( _doorPurchaseHoldProgress < 1.0f )
			return;

		_doorPurchaseHoldProgress = 1.0f;
		_hasTriggeredDoorPurchase = true;
		RequestBuyLookedDoor();
	}

	public void HandleDoorKeyInput()
	{
		if ( !IsLocalPlayer )
			return;

		if ( Input.Pressed( "attack1" ) )
		{
			RequestSetLookedDoorLockState( true );
			Input.Clear( "attack1" );
			return;
		}

		if ( !Input.Pressed( "attack2" ) )
			return;

		RequestSetLookedDoorLockState( false );
		Input.Clear( "attack2" );
	}

	void HandleDoorSellInput()
	{
		if ( !IsLocalPlayer || !Input.Pressed( "reload" ) )
			return;

		if ( !TryGetLookedRoleplayDoor( out var roleplayDoor ) )
			return;

		if ( !roleplayDoor.IsOwnedBy( Network.Owner ) )
			return;

		RequestSellLookedDoor();
		Input.Clear( "reload" );
	}

	void StartDoorPurchaseHold( RoleplayDoor roleplayDoor )
	{
		_doorPurchaseTarget = roleplayDoor;
		_doorPurchaseHoldElapsed = 0;
		_doorPurchaseHoldProgress = 0.0f;
		_hasTriggeredDoorPurchase = false;
		_isDoorPurchaseHolding = true;
	}

	void ResetDoorPurchaseHold()
	{
		_doorPurchaseTarget = null;
		_doorPurchaseHoldProgress = 0.0f;
		_hasTriggeredDoorPurchase = false;
		_isDoorPurchaseHolding = false;
	}

	public void HandleDoorLockpickInput()
	{
		if ( !IsLocalPlayer )
			return;

		if ( !TryGetLookedRoleplayDoor( out var roleplayDoor ) )
		{
			ResetDoorLockpickHold();
			return;
		}

		if ( !roleplayDoor.Door.IsLocked && roleplayDoor.CanUseDoor( this ) )
		{
			if ( Input.Pressed( "attack1" ) )
			{
				RequestUseLookedDoor();
				Input.Clear( "attack1" );
			}

			ResetDoorLockpickHold();
			return;
		}

		if ( !roleplayDoor.CanAttemptLockpick( this ) )
		{
			if ( Input.Pressed( "attack1" ) && roleplayDoor.CanUseDoor( this ) )
			{
				RequestUseLookedDoor();
				Input.Clear( "attack1" );
			}

			ResetDoorLockpickHold();
			return;
		}

		if ( !Input.Down( "attack1" ) )
		{
			ResetDoorLockpickHold();
			return;
		}

		if ( _doorLockpickTarget != roleplayDoor )
		{
			StartDoorLockpickHold( roleplayDoor );
		}

		_isDoorLockpickHolding = true;
		Input.Clear( "attack1" );
		PlayDoorLockpickAttemptSoundIfReady();

		if ( _hasTriggeredDoorLockpick )
		{
			_doorLockpickHoldProgress = 1.0f;
			return;
		}

		_doorLockpickHoldProgress = Math.Clamp( _doorLockpickHoldElapsed.Relative / DoorLockpickHoldDuration, 0.0f, 1.0f );

		if ( _doorLockpickHoldProgress < 1.0f )
			return;

		_doorLockpickHoldProgress = 1.0f;
		_hasTriggeredDoorLockpick = true;
		RequestLockpickLookedDoor();
	}

	void StartDoorLockpickHold( RoleplayDoor roleplayDoor )
	{
		ResetDoorLockpickHold();
		_doorLockpickTarget = roleplayDoor;
		_doorLockpickHoldElapsed = 0;
		_doorLockpickHoldProgress = 0.0f;
		_hasTriggeredDoorLockpick = false;
		_isDoorLockpickHolding = true;
		_timeSinceDoorLockpickAttemptSound = DoorLockpickAttemptSoundInterval;
	}

	void ResetDoorLockpickHold()
	{
		_doorLockpickTarget = null;
		_doorLockpickHoldProgress = 0.0f;
		_hasTriggeredDoorLockpick = false;
		_isDoorLockpickHolding = false;
		_timeSinceDoorLockpickAttemptSound = 0;
	}

	void PlayDoorLockpickAttemptSoundIfReady()
	{
		if ( _timeSinceDoorLockpickAttemptSound < DoorLockpickAttemptSoundInterval )
			return;

		_timeSinceDoorLockpickAttemptSound = 0;
		RequestPlayDoorLockpickAttemptSound();
	}


	void TryBuyLookedDoor()
	{
		if ( !Networking.IsHost || Network.Owner is null )
			return;

		if ( !TryGetLookedRoleplayDoor( out var roleplayDoor ) )
		{
			Notices.SendNotice( Network.Owner, "block", Color.Red, "Look at a roleplay door first.", 3 );
			return;
		}

		if ( roleplayDoor.TryBuy( this, out var error ) )
		{
			var price = Math.Max( 0, roleplayDoor.PurchasePrice );
			PlayDoorActionSound( "sounds/ui/ui.spawn.sound" );
			Notices.SendNotice( Network.Owner, "$", Color.Green, $"Door purchased for ${price:n0}.", 3 );
			return;
		}

		Notices.SendNotice( Network.Owner, "block", Color.Red, error, 3 );
	}

	void TrySetLookedDoorLockState( bool locked )
	{
		if ( !Networking.IsHost || Network.Owner is null )
			return;

		if ( !IsHoldingDoorKeys() )
		{
			Notices.SendNotice( Network.Owner, "key", Color.Red, "Equip your keys first.", 3 );
			return;
		}

		if ( !TryGetLookedRoleplayDoor( out var roleplayDoor ) )
		{
			TrySetLookedVehicleLockState( locked );
			return;
		}

		if ( roleplayDoor.TrySetLocked( this, locked, out var error ) )
		{
			var message = locked ? "Door locked." : "Door unlocked.";
			var icon = locked ? "lock" : "lock_open";
			Notices.SendNotice( Network.Owner, icon, Color.Green, message, 3 );
			return;
		}

		Notices.SendNotice( Network.Owner, "block", Color.Red, error, 3 );
	}

	void TryToggleLookedDoorLock()
	{
		if ( !Networking.IsHost )
			return;

		if ( TryGetLookedRoleplayDoor( out var roleplayDoor ) )
		{
			TrySetLookedDoorLockState( !roleplayDoor.Door.IsLocked );
			return;
		}

		TryToggleLookedVehicleLock();
	}

	void TrySellLookedDoor()
	{
		if ( !Networking.IsHost || Network.Owner is null )
			return;

		if ( !TryGetLookedRoleplayDoor( out var roleplayDoor ) )
		{
			Notices.SendNotice( Network.Owner, "block", Color.Red, "Look at a roleplay door first.", 3 );
			return;
		}

		if ( roleplayDoor.TrySell( this, out var refund, out var error ) )
		{
			PlayDoorActionSound( "sounds/ui/ui.undo.sound" );
			Notices.SendNotice( Network.Owner, "$", Color.Green, $"Door sold for ${refund:n0}.", 3 );
			return;
		}

		Notices.SendNotice( Network.Owner, "block", Color.Red, error, 3 );
	}

	void TryLockpickLookedDoor()
	{
		if ( !Networking.IsHost || Network.Owner is null )
			return;

		if ( !TryGetLookedRoleplayDoor( out var roleplayDoor ) )
		{
			Notices.SendNotice( Network.Owner, "block", Color.Red, "Look at a roleplay door first.", 3 );
			return;
		}

		if ( roleplayDoor.TryLockpick( this, out var error ) )
		{
			ResetDoorLockpickHold();
			Notices.SendNotice( Network.Owner, "key", Color.Green, "Lockpick succeeded.", 3 );
			return;
		}

		ResetDoorLockpickHold();
		Notices.SendNotice( Network.Owner, "block", Color.Red, error, 3 );
	}

	[Rpc.Host]
	void RequestUseLookedDoor()
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		if ( !TryGetLookedRoleplayDoor( out var roleplayDoor ) )
			return;

		if ( !roleplayDoor.CanUseDoor( this ) )
			return;

		roleplayDoor.Door.ToggleFromServer( GameObject );
	}

	[Rpc.Host]
	void RequestUseLookedPressable()
	{
		if ( Rpc.Caller != Network.Owner )
		{
			Log.Warning( $"[PressableDebug] RequestUseLookedPressable rejected for {DisplayName}: caller={Rpc.Caller?.DisplayName ?? "null"}, owner={Network.Owner?.DisplayName ?? "null"}." );
			return;
		}

		if ( !TryGetLookedPressable( out var pressable ) )
		{
			Log.Warning( $"[PressableDebug] Server found no looked pressable for {DisplayName}." );
			return;
		}

		Log.Info( $"[PressableDebug] Server found pressable {GetPressableDebugName( pressable )} for {DisplayName}." );
		TryUsePressable( pressable );
	}

	[Rpc.Host]
	public static void RequestUseLookedPressableHost( Guid localPlayerId )
	{
		var player = FindForConnection( Rpc.Caller );
		if ( !player.IsValid() )
		{
			Log.Warning( $"[PressableDebug] Static pressable RPC rejected: no Player found for {Rpc.Caller?.DisplayName ?? "unknown"}." );
			return;
		}

		if ( localPlayerId != Guid.Empty && player.PlayerId != localPlayerId )
			Log.Warning( $"[PressableDebug] Static pressable RPC player id mismatch. CallerPlayer={player.DisplayName}, LocalPlayerId={localPlayerId}, HostPlayerId={player.PlayerId}." );

		if ( !player.TryGetLookedPressable( out var pressable ) )
		{
			Log.Warning( $"[PressableDebug] Static server found no looked pressable for {player.DisplayName}." );
			return;
		}

		Log.Info( $"[PressableDebug] Static server found pressable {GetPressableDebugName( pressable )} for {player.DisplayName}." );
		player.TryUsePressable( pressable );
	}

	[Rpc.Host]
	void RequestUsePressable( GameObject pressableObject )
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		var pressable = FindPressable( pressableObject );
		if ( pressable is null )
			return;

		TryUsePressable( pressable );
	}

	void TryUsePressable( Component.IPressable pressable )
	{
		if ( !CanReachPressable( pressable ) )
		{
			Log.Warning( $"[PressableDebug] Server reach check failed for {DisplayName} -> {GetPressableDebugName( pressable )}." );
			return;
		}

		var e = new IPressable.Event { Source = Controller };
		if ( !pressable.CanPress( e ) )
		{
			if ( pressable is CarPressTarget )
			{
				Log.Warning( $"[PressableDebug] Server CarPressTarget CanPress failed for {DisplayName}; attempting Press anyway -> {GetPressableDebugName( pressable )}." );
				pressable.Press( e );
				return;
			}

			Log.Warning( $"[PressableDebug] Server CanPress failed for {DisplayName} -> {GetPressableDebugName( pressable )}." );
			return;
		}

		Log.Info( $"[PressableDebug] Server pressing {GetPressableDebugName( pressable )} for {DisplayName}." );
		pressable.Press( e );
		pressable.Release( e );
	}

	[Rpc.Host]
	void RequestBuyLookedDoor()
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		TryBuyLookedDoor();
	}

	[Rpc.Host]
	void RequestSetLookedDoorLockState( bool locked )
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		TrySetLookedDoorLockState( locked );
	}

	[Rpc.Host]
	void RequestToggleLookedDoorLock()
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		TryToggleLookedDoorLock();
	}

	[Rpc.Host]
	void RequestSellLookedDoor()
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		TrySellLookedDoor();
	}

	[Rpc.Host]
	public void RequestLockpickLookedDoor()
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		TryLockpickLookedDoor();
	}

	[Rpc.Host]
	void RequestPlayDoorLockpickAttemptSound()
	{
		if ( Rpc.Caller != Network.Owner )
			return;

		if ( !TryGetLookedRoleplayDoor( out var roleplayDoor ) )
			return;

		roleplayDoor.TryPlayLockpickAttemptSound( this );
	}

	bool TryGetLookedRoleplayDoor( out RoleplayDoor roleplayDoor )
	{
		roleplayDoor = null;

		var trace = Scene.Trace.Ray( EyeTransform.ForwardRay, DoorCommandTraceDistance )
			.IgnoreGameObjectHierarchy( GameObject )
			.WithoutTags( "player" )
			.Run();

		if ( !trace.Hit )
			return false;

		roleplayDoor = FindRoleplayDoor( trace.GameObject );
		return roleplayDoor.IsValid() && CanReachGameObject( roleplayDoor.GameObject );
	}

	public bool CanInteractWithRoleplayDoor( RoleplayDoor roleplayDoor )
	{
		return roleplayDoor.IsValid()
			&& TryGetLookedRoleplayDoor( out var lookedDoor )
			&& lookedDoor == roleplayDoor;
	}

	public bool CanInteractWithPressable( Component.IPressable pressable )
	{
		return pressable is not null
			&& TryGetLookedPressableForTooltip( out var lookedPressable )
			&& IsSamePressableTarget( lookedPressable, pressable );
	}

	bool TryGetLookedPressable( out Component.IPressable pressable )
	{
		pressable = null;

		if ( !TryGetLookedPressableForTooltip( out pressable ) )
			return false;

		var e = new IPressable.Event { Source = Controller };
		var canPress = pressable.CanPress( e );
		if ( !canPress )
		{
			Log.Warning( $"[PressableDebug] CanPress false while looking at {GetPressableDebugName( pressable )} for {DisplayName}." );
			return pressable is CarPressTarget;
		}

		return true;
	}

	bool TryGetLookedPressableForTooltip( out Component.IPressable pressable )
	{
		pressable = null;

		if ( !TryFindLookedPressable( 0f, out pressable )
			&& !TryFindLookedPressable( PressableTraceRadius, out pressable ) )
			return false;

		return CanReachPressable( pressable );
	}

	bool TryFindLookedPressable( float radius, out Component.IPressable pressable )
	{
		pressable = null;

		var trace = Scene.Trace.Ray( EyeTransform.ForwardRay, DoorCommandTraceDistance )
			.IgnoreGameObjectHierarchy( GameObject )
			.WithoutTags( "player" );

		if ( radius > 0f )
			trace = trace.Radius( radius );

		var result = trace.Run();
		if ( !result.Hit )
			return false;

		pressable = FindPressable( result.GameObject );
		return pressable is not null;
	}

	static Component.IPressable FindPressable( GameObject gameObject )
	{
		for ( var current = gameObject; current.IsValid(); current = current.Parent )
		{
			var pressable = current.Components.GetAll<Component>( FindMode.EverythingInSelf )
				.OfType<Component.IPressable>()
				.FirstOrDefault();

			if ( pressable is not null )
				return pressable;
		}

		if ( gameObject.IsValid() )
		{
			var childPressable = gameObject.Components.GetAll<Component>( FindMode.EverythingInSelfAndDescendants )
				.OfType<Component.IPressable>()
				.FirstOrDefault();

			if ( childPressable is not null )
				return childPressable;
		}

		return null;
	}

	static GameObject GetPressableGameObject( Component.IPressable pressable )
	{
		return pressable is Component component ? component.GameObject : null;
	}

	bool CanReachPressable( Component.IPressable pressable )
	{
		if ( pressable is BaseChair chair && chair.IsValid() && Controller.IsValid() )
			return chair.WorldPosition.Distance( Controller.WorldPosition ) <= DoorInteractionDistance
				&& HasLineOfSightToPressable( pressable, chair.WorldPosition );

		var gameObject = GetPressableGameObject( pressable );
		if ( !gameObject.IsValid() || !Controller.IsValid() )
			return false;

		if ( !CanReachGameObject( gameObject, out var target ) )
			return false;

		return HasLineOfSightToPressable( pressable, target );
	}

	bool CanReachGameObject( GameObject gameObject )
	{
		return CanReachGameObject( gameObject, out _ );
	}

	bool CanReachGameObject( GameObject gameObject, out Vector3 target )
	{
		target = default;
		if ( !gameObject.IsValid() || !Controller.IsValid() )
			return false;

		var bounds = gameObject.GetBounds();
		var playerPosition = Controller.WorldPosition + Vector3.Up * 36f;
		if ( bounds.Size.LengthSquared <= 1f )
		{
			target = gameObject.WorldPosition;
			return target.Distance( playerPosition ) <= DoorInteractionDistance;
		}

		target = bounds.ClosestPoint( playerPosition );
		return target.Distance( playerPosition ) <= DoorInteractionDistance;
	}

	bool HasLineOfSightToPressable( Component.IPressable pressable, Vector3 target )
	{
		if ( !Controller.IsValid() )
			return false;

		var result = Scene.Trace.Ray( EyeTransform.Position, target )
			.IgnoreGameObjectHierarchy( GameObject )
			.WithoutTags( "player" )
			.Run();

		if ( !result.Hit )
			return false;

		return IsSamePressableTarget( FindPressable( result.GameObject ), pressable );
	}

	static bool IsSamePressableTarget( Component.IPressable hitPressable, Component.IPressable expectedPressable )
	{
		if ( hitPressable is null || expectedPressable is null )
			return false;

		if ( hitPressable == expectedPressable )
			return true;

		var hitObject = GetPressableGameObject( hitPressable );
		var expectedObject = GetPressableGameObject( expectedPressable );
		return hitObject.IsValid()
			&& expectedObject.IsValid()
			&& hitObject.Root == expectedObject.Root;
	}

	static string GetPressableDebugName( Component.IPressable pressable )
	{
		return pressable is Component component && component.IsValid()
			? $"{component.GetType().Name} on {component.GameObject.Name}"
			: pressable?.GetType().Name ?? "null";
	}

	static RoleplayDoor FindRoleplayDoor( GameObject gameObject )
	{
		for ( var current = gameObject; current.IsValid(); current = current.Parent )
		{
			var roleplayDoor = current.GetComponent<RoleplayDoor>();
			if ( roleplayDoor.IsValid() )
				return roleplayDoor;
		}

		return null;
	}

	bool IsHoldingDoorKeys()
	{
		var inventory = GetComponent<PlayerInventory>();
		return inventory.IsValid() && inventory.ActiveWeapon is KeyWeapon;
	}

	[Rpc.Owner( NetFlags.HostOnly )]
	void PlayDoorActionSound( string soundEvent )
	{
		if ( string.IsNullOrWhiteSpace( soundEvent ) )
			return;

		Sound.Play( soundEvent );
	}

	[Rpc.Broadcast]
	public void PlayDoorLockpickAttemptSound()
	{
		if ( Application.IsDedicatedServer )
			return;

		var sound = Sound.Play( DoorLockpickAttemptSoundEvent, WorldPosition );
		if ( IsLocalPlayer && sound.IsValid() )
		{
			sound.SpacialBlend = 0;
		}
	}
}
