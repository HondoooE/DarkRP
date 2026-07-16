using Sandbox.Driving;
using Sandbox.UI;

public sealed partial class Player
{
	const string VehicleLeaveCommand = "rp_vehicle_leave";
	const string VehicleLockSoundEvent = "sounds/vehicle_lock.sound";
	const string VehicleUnlockSoundEvent = "sounds/vehicle_unlock.sound";
	const float VehicleTraceDistance = 85.0f;
	const float VehicleUseDistance = 45.0f;
	const float VehicleTraceRadius = 8.0f;

	void TrySetLookedVehicleLockState( bool locked )
	{
		if ( !Networking.IsHost || Network.Owner is null )
			return;

		if ( !TryGetLookedVehicle( out var vehicle ) )
		{
			Notices.SendNotice( Network.Owner, "block", Color.Red, "Look at a roleplay door or vehicle first.", 3 );
			return;
		}

		if ( !CanControlVehicleLocks( vehicle ) )
		{
			Notices.SendNotice( Network.Owner, "block", Color.Red, "Only the vehicle owner can do that.", 3 );
			return;
		}

		if ( vehicle.DoorsLocked == locked )
		{
			var already = locked ? "Vehicle is already locked." : "Vehicle is already unlocked.";
			Notices.SendNotice( Network.Owner, locked ? "lock" : "lock_open", Color.Yellow, already, 3 );
			return;
		}

		vehicle.DoorsLocked = locked;
		PlayVehicleLockSound( vehicle.GameObject, locked );

		var message = locked ? "Vehicle locked." : "Vehicle unlocked.";
		var icon = locked ? "lock" : "lock_open";
		Notices.SendNotice( Network.Owner, icon, Color.Green, message, 3 );
	}

	bool TryToggleLookedVehicleLock()
	{
		if ( !Networking.IsHost || !TryGetLookedVehicle( out var vehicle ) )
			return false;

		TrySetLookedVehicleLockState( !vehicle.DoorsLocked );
		return true;
	}

	bool TryGetLookedVehicle( out Vehicle vehicle )
	{
		vehicle = null;

		if ( !TryFindLookedVehicle( 0f, out vehicle )
			&& !TryFindLookedVehicle( VehicleTraceRadius, out vehicle ) )
			return false;

		return vehicle.IsValid();
	}

	public bool CanInteractWithVehicle( Vehicle vehicle )
	{
		return vehicle.IsValid()
			&& TryGetLookedVehicle( out var lookedVehicle )
			&& lookedVehicle == vehicle;
	}

	bool TryGetCurrentVehicleSeat( out Seat seat )
	{
		seat = null;

		if ( !Controller.IsValid() || Game.ActiveScene is null )
			return false;

		seat = Controller.Components.Get<Seat>( FindMode.EverythingInAncestors );
		if ( seat.IsValid() )
			return true;

		seat = Game.ActiveScene.GetAllComponents<Seat>()
			.FirstOrDefault( x => x.IsValid() && (x.TrackedOccupant == Controller || x.Occupant == Controller) );
		if ( seat.IsValid() )
			return true;

		var chair = Game.ActiveScene.GetAllComponents<BaseChair>()
			.FirstOrDefault( x => x.IsValid() && x.GetOccupant() == Controller );
		seat = chair as Seat;

		return seat.IsValid();
	}

	bool CanReachVehicle( Vehicle vehicle )
	{
		if ( !vehicle.IsValid() || !Controller.IsValid() )
			return false;

		var bounds = vehicle.GameObject.GetBounds();
		var playerPosition = Controller.WorldPosition + Vector3.Up * 36f;
		return bounds.ClosestPoint( playerPosition ).Distance( playerPosition ) <= VehicleUseDistance;
	}

	public void RequestLeaveCurrentVehicleSeat()
	{
		Log.Info( $"[VehicleSeatDebug] Sending static leave RPC for {DisplayName}." );
		Player.RequestLeaveCurrentVehicleSeatHost( PlayerId );
	}

	public void RequestUseCurrentVehicle()
	{
		Log.Info( $"[VehicleSeatDebug] Sending vehicle use RPC for {DisplayName}." );
		RequestUseLookedVehicle();
	}

	[Rpc.Host]
	void RequestUseLookedVehicle()
	{
		if ( Rpc.Caller != Network.Owner )
		{
			Log.Warning( $"[VehicleSeatDebug] RequestUseLookedVehicle rejected for {DisplayName}: caller={Rpc.Caller?.DisplayName ?? "null"}, owner={Network.Owner?.DisplayName ?? "null"}." );
			return;
		}

		if ( Sandbox.Driving.Car.TryExitAny( this ) )
		{
			Log.Info( $"[VehicleSeatDebug] RequestUseLookedVehicle exited vehicle for {DisplayName}." );
			return;
		}

		if ( !TryGetLookedVehicle( out var vehicle ) || vehicle is not Sandbox.Driving.Car car )
		{
			Log.Warning( $"[VehicleSeatDebug] RequestUseLookedVehicle found no car for {DisplayName}." );
			return;
		}

		Log.Info( $"[VehicleSeatDebug] RequestUseLookedVehicle entering {car.GameObject.Name} for {DisplayName}." );
		if ( car.TryEnter( this ) )
		{
			Log.Info( $"[VehicleSeatDebug] RequestUseLookedVehicle entered {car.GameObject.Name} for {DisplayName}." );
			return;
		}

		Log.Warning( $"[VehicleSeatDebug] RequestUseLookedVehicle failed to enter {car.GameObject.Name} for {DisplayName}." );
	}

	[Rpc.Host]
	public static void RequestLeaveCurrentVehicleSeatHost( Guid localPlayerId )
	{
		var player = FindForConnection( Rpc.Caller );
		if ( !player.IsValid() )
		{
			Log.Warning( $"[VehicleSeatDebug] Static leave RPC rejected: no Player found for {Rpc.Caller?.DisplayName ?? "unknown"}." );
			return;
		}

		if ( localPlayerId != Guid.Empty && player.PlayerId != localPlayerId )
			Log.Warning( $"[VehicleSeatDebug] Static leave RPC player id mismatch. CallerPlayer={player.DisplayName}, LocalPlayerId={localPlayerId}, HostPlayerId={player.PlayerId}." );

		Log.Info( $"[VehicleSeatDebug] Static leave RPC accepted for {player.DisplayName} from {Rpc.Caller?.DisplayName ?? "unknown"}." );
		player.TryLeaveCurrentVehicleSeat();
	}

	[ConCmd( VehicleLeaveCommand, ConVarFlags.Server, Help = "Leave the current vehicle seat." )]
	public static void LeaveCurrentVehicleSeatCommand( Connection source )
	{
		if ( source is null )
		{
			Log.Warning( "[VehicleSeatDebug] Leave command rejected: source connection was null." );
			return;
		}

		var player = FindForConnection( source );
		if ( !player.IsValid() )
		{
			Log.Warning( $"[VehicleSeatDebug] Leave command rejected: no Player found for {source.DisplayName}." );
			return;
		}

		Log.Info( $"[VehicleSeatDebug] Leave command accepted for {player.DisplayName} from {source.DisplayName}." );
		player.TryLeaveCurrentVehicleSeat();
	}

	public void TryLeaveCurrentVehicleSeat()
	{
		if ( !Networking.IsHost )
		{
			Log.Warning( $"[VehicleSeatDebug] TryLeaveCurrentVehicleSeat ignored for {DisplayName}: not host." );
			return;
		}

		if ( Car.TryExitAny( this ) )
		{
			Log.Info( $"[VehicleSeatDebug] TryLeaveCurrentVehicleSeat exited custom vehicle for {DisplayName}." );
			return;
		}

		if ( !TryGetCurrentVehicleSeat( out var seat ) )
		{
			Log.Warning( $"[VehicleSeatDebug] Host could not find a current vehicle seat for {DisplayName}. Controller valid={Controller.IsValid()}." );
			return;
		}

		Log.Info( $"[VehicleSeatDebug] Host found seat {seat.GameObject.Name} for {DisplayName}. Occupant={seat.Occupant.IsValid()}, Tracked={seat.TrackedOccupant.IsValid()}." );
		seat.ForceLeavePlayer( Controller );
	}

	bool TryFindLookedVehicle( float radius, out Vehicle vehicle )
	{
		vehicle = null;

		var trace = Scene.Trace.Ray( EyeTransform.ForwardRay, VehicleTraceDistance )
			.IgnoreGameObjectHierarchy( GameObject )
			.WithoutTags( "player" );

		if ( radius > 0f )
			trace = trace.Radius( radius );

		var result = trace.Run();
		if ( !result.Hit )
			return false;

		vehicle = FindVehicle( result.GameObject );
		return vehicle.IsValid() && CanReachVehicle( vehicle );
	}

	static Vehicle FindVehicle( GameObject gameObject )
	{
		for ( var current = gameObject; current.IsValid(); current = current.Parent )
		{
			var vehicle = current.GetComponent<Vehicle>();
			if ( vehicle.IsValid() )
				return vehicle;
		}

		return null;
	}

	bool CanControlVehicleLocks( Vehicle vehicle )
	{
		if ( !vehicle.IsValid() || Network.Owner is null )
			return false;

		return ObjectAccess.TryGetOwnable( vehicle.GameObject, out var ownable )
			&& ownable.Owner == Network.Owner;
	}

	[Rpc.Broadcast]
	void PlayVehicleLockSound( GameObject target, bool locked )
	{
		if ( Application.IsDedicatedServer )
			return;

		if ( !target.IsValid() )
			return;

		var soundEvent = ResourceLibrary.Get<SoundEvent>( locked ? VehicleLockSoundEvent : VehicleUnlockSoundEvent );
		if ( soundEvent is null )
			return;

		Sound.Play( soundEvent, target.WorldPosition );
	}
}
