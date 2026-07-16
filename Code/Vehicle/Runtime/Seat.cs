namespace Sandbox.Driving;

public sealed class Seat : BaseChair, IPlayerControllable
{
	private const float SeatCooldownSeconds = 1.0f;
	private readonly record struct SeatRegistration( Connection Connection, Seat Seat, GameObject PlayerObject );

	private static readonly Dictionary<Guid, RealTimeSince> LastSeatAction = [];
	private static readonly HashSet<Guid> CooldownBypass = [];
	private static readonly Dictionary<Guid, SeatRegistration> RegisteredSeats = [];

	[Property] public bool IsDriver { get; set; } = true;
	[Property] public GameObject LeftFoot { get; set; }
	[Property] public GameObject RightFoot { get; set; }
	[Property] public GameObject LeftHand { get; set; }
	[Property] public GameObject RightHand { get; set; }

	public Vehicle Vehicle { get; private set; }
	[Sync( SyncFlags.FromHost )] public GameObject TrackedOccupantObject { get; private set; }
	public PlayerController TrackedOccupant => TrackedOccupantObject.IsValid()
		? TrackedOccupantObject.Components.Get<PlayerController>( FindMode.EverythingInSelfAndDescendants )
		: null;
	public PlayerController Occupant => GetOccupant().IsValid() ? GetOccupant() : TrackedOccupant;

	protected override void OnAwake()
	{
		base.OnAwake();
		Vehicle = Components.Get<Vehicle>( FindMode.EverythingInSelfAndAncestors );
	}

	public override bool CanEnter( PlayerController player )
	{
		if ( !player.IsValid() )
			return false;

		if ( Vehicle?.DoorsLocked == true )
			return false;

		var ownerId = player.Network?.Owner?.Id ?? Guid.Empty;
		if ( IsOnCooldown( ownerId ) )
			return false;

		if ( GetOccupant().IsValid() )
			return false;

		if ( player.Components.Get<BaseChair>( FindMode.EverythingInAncestors ).IsValid() )
			return false;

		if ( !base.CanEnter( player ) )
			return false;

		var collider = player.Components.Get<Collider>( FindMode.EverythingInSelfAndDescendants );
		if ( collider.IsValid() )
			collider.Enabled = false;

		SetCooldown( ownerId );
		return true;
	}

	public override bool CanLeave( PlayerController player )
	{
		Log.Info( $"[VehicleSeatDebug] CanLeave started. Seat={GameObject.Name}, Player={GetDebugPlayerName( player )}, GetOccupant={GetOccupant().IsValid()}, Tracked={TrackedOccupant.IsValid()}." );

		var ownerId = player.Network?.Owner?.Id ?? Guid.Empty;
		var exitPoint = GetOrCreateExitPoint( player );
		ExitPoints = exitPoint.IsValid() ? [exitPoint] : [];
		if ( !base.CanLeave( player ) )
		{
			Log.Warning( $"[VehicleSeatDebug] base.CanLeave returned false. Seat={GameObject.Name}, Player={GetDebugPlayerName( player )}, ExitPoint={exitPoint.IsValid()}." );
			return false;
		}

		var collider = player.Components.Get<Collider>( FindMode.EverythingInSelfAndDescendants );
		if ( collider.IsValid() )
			collider.Enabled = true;

		if ( IsDriver && Vehicle is Car car && car.Controller.Handbrake > 0.5f )
			car.ApplyExitParkingBrake();

		ClearPlayerSeatAnimation( player );
		ClearPlayerSeatAnimationForEveryone( player.GameObject );
		if ( TrackedOccupant == player )
			TrackedOccupantObject = null;
		ClearSeatRegistration( player );

		SetCooldown( ownerId );
		Log.Info( $"[VehicleSeatDebug] CanLeave completed. Seat={GameObject.Name}, Player={GetDebugPlayerName( player )}." );
		return true;
	}

	private GameObject GetOrCreateExitPoint( PlayerController player )
	{
		var exitPoint = GameObject.Children.FirstOrDefault( x => x.Name == "vehicle_exit_point" );
		if ( !exitPoint.IsValid() )
		{
			exitPoint = new GameObject( true, "vehicle_exit_point" );
			exitPoint.Parent = GameObject;
		}

		var side = GetSeatExitSide();

		var desired = WorldPosition + side * 56f + WorldRotation.Backward * 12f + Vector3.Up * 12f;
		var trace = Scene.Trace.Ray( desired + Vector3.Up * 48f, desired + Vector3.Down * 96f )
			.WithoutTags( "player" )
			.IgnoreGameObjectHierarchy( GameObject.Root )
			.Run();

		exitPoint.WorldPosition = trace.Hit ? trace.HitPosition + Vector3.Up * 4f : desired;
		exitPoint.WorldRotation = Rotation.LookAt( -side.WithZ( 0 ).Normal, Vector3.Up );
		return exitPoint;
	}

	private Vector3 GetSeatExitSide()
	{
		if ( !Vehicle.IsValid() )
			return WorldRotation.Right;

		var vehicleLocalSeat = Vehicle.WorldTransform.PointToLocal( WorldPosition );
		var vehicleLocalCenter = Vehicle.WorldTransform.PointToLocal( Vehicle.GameObject.GetBounds().Center );
		return vehicleLocalSeat.y >= vehicleLocalCenter.y
			? Vehicle.WorldRotation.Left
			: Vehicle.WorldRotation.Right;
	}

	public override void OnParentDestroy()
	{
		if ( Occupant.IsValid() )
			Eject( Occupant );

		ClearSeatRegistration( this );
	}

	public bool TryEnter( PlayerController player )
	{
		if ( !CanEnter( player ) )
			return false;

		Sit( player );
		TrackedOccupantObject = player.GameObject;
		RegisterSeatOccupant( player );
		return true;
	}

	public void ForceLeave()
	{
		if ( !Occupant.IsValid() )
			return;

		ForceLeavePlayer( Occupant );
	}

	public void ForceLeavePlayer( PlayerController player )
	{
		if ( !player.IsValid() )
		{
			Log.Warning( $"[VehicleSeatDebug] ForceLeavePlayer ignored on {GameObject.Name}: player invalid." );
			return;
		}

		Log.Info( $"[VehicleSeatDebug] ForceLeavePlayer calling AskToLeave. Seat={GameObject.Name}, Player={GetDebugPlayerName( player )}." );
		WithoutCooldown( player, () => AskToLeave( player ) );
		Log.Info( $"[VehicleSeatDebug] ForceLeavePlayer returned from AskToLeave. Seat={GameObject.Name}, Player={GetDebugPlayerName( player )}, StillOccupant={Occupant == player}." );
	}

	public void ClearVehicleOccupant( PlayerController player )
	{
		if ( player.IsValid() && TrackedOccupant == player )
			TrackedOccupantObject = null;

		ClearSeatRegistration( player );
		ClearPlayerSeatAnimation( player );
	}

	public void ForceLocalClientLeave( Player player )
	{
		if ( !player.IsValid() || !player.Controller.IsValid() )
			return;

		var controller = player.Controller;
		Eject( controller );
		player.GameObject.SetParent( null, true );

		controller.WishVelocity = Vector3.Zero;
		if ( controller.Body.IsValid() )
		{
			controller.Body.Velocity = Vector3.Zero;
			controller.Body.AngularVelocity = Vector3.Zero;
		}

		ClearPlayerSeatAnimation( controller );
		Log.Info( $"[VehicleSeatDebug] Local client forced leave for {player.DisplayName} from {GameObject.Name}." );
	}

	public void ForceLocalClientLeaveAt( Player player, Vector3 position, Rotation rotation )
	{
		if ( !player.IsValid() || !player.Controller.IsValid() )
			return;

		ForceLocalClientLeave( player );
		player.WorldPosition = position;
		player.Controller.WorldPosition = position;
		player.WorldRotation = rotation;
		player.Controller.EyeAngles = rotation.Angles();

		if ( player.Controller.Body.IsValid() )
		{
			player.Controller.Body.Velocity = Vector3.Zero;
			player.Controller.Body.AngularVelocity = Vector3.Zero;
		}
	}

	public void ForceLocalClientLeaveFromServer( Player player, Transform exitTransform )
	{
		if ( !Networking.IsHost || !player.IsValid() || player.Network.Owner is null )
			return;

		using ( Rpc.FilterInclude( player.Network.Owner ) )
		{
			ForceLocalClientLeaveRpc( player.GameObject, exitTransform.Position, exitTransform.Rotation );
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	private void ForceLocalClientLeaveRpc( GameObject playerObject, Vector3 position, Rotation rotation )
	{
		if ( Application.IsDedicatedServer || Networking.IsHost )
			return;

		var player = playerObject.Components.Get<Player>( FindMode.EverythingInSelfAndDescendants );
		if ( !player.IsValid() || !player.IsLocalPlayer || !player.Controller.IsValid() )
			return;

		ForceLocalClientLeaveAt( player, position, rotation );
	}

	public bool TryHandleRegisteredExitInput()
	{
		if ( !TryGetRegisteredOccupant( this, out var occupant, out var connection ) )
			return false;

		if ( IsOnCooldown( connection.Id ) )
			return false;

		if ( !connection.Down( "use" ) )
			return false;

		Log.Info( $"[VehicleSeatDebug] Host registered seat exit for {GetDebugPlayerName( occupant )} in {GameObject.Name}." );
		ForceLeavePlayer( occupant );
		return true;
	}

	public override Transform CalculateEyeTransform( PlayerController controller )
	{
		if ( !controller.IsProxy && controller.ThirdPerson && Vehicle?.CameraUpdate( controller ) is Transform tx )
			return tx;

		return base.CalculateEyeTransform( controller );
	}

	public override void UpdatePlayerAnimator( PlayerController controller, SkinnedModelRenderer renderer )
	{
		base.UpdatePlayerAnimator( controller, renderer );
		ApplyIk( renderer, "hand_left", LeftHand );
		ApplyIk( renderer, "hand_right", RightHand );
		ApplyIk( renderer, "foot_left", LeftFoot );
		ApplyIk( renderer, "foot_right", RightFoot );
	}

	private static bool IsOnCooldown( Guid playerId )
	{
		return playerId != Guid.Empty
			&& !CooldownBypass.Contains( playerId )
			&& LastSeatAction.TryGetValue( playerId, out var elapsed )
			&& elapsed < SeatCooldownSeconds;
	}

	private static void SetCooldown( Guid playerId )
	{
		if ( playerId != Guid.Empty )
			LastSeatAction[playerId] = 0;
	}

	private void RegisterSeatOccupant( PlayerController player )
	{
		var connection = player.Network?.Owner;
		if ( connection is null )
			return;

		RegisteredSeats[connection.Id] = new SeatRegistration( connection, this, player.GameObject );
		Log.Info( $"[VehicleSeatDebug] Registered {GetDebugPlayerName( player )} in {GameObject.Name} for server-side exit." );
	}

	private static void ClearSeatRegistration( PlayerController player )
	{
		var ownerId = player.Network?.Owner?.Id ?? Guid.Empty;
		if ( ownerId != Guid.Empty )
			RegisteredSeats.Remove( ownerId );
	}

	private static void ClearSeatRegistration( Seat seat )
	{
		foreach ( var entry in RegisteredSeats.ToArray() )
		{
			if ( entry.Value.Seat == seat )
				RegisteredSeats.Remove( entry.Key );
		}
	}

	private static bool TryGetRegisteredOccupant( Seat seat, out PlayerController occupant, out Connection connection )
	{
		occupant = null;
		connection = null;

		foreach ( var entry in RegisteredSeats.ToArray() )
		{
			var registration = entry.Value;
			if ( !registration.Seat.IsValid() || !registration.PlayerObject.IsValid() )
			{
				RegisteredSeats.Remove( entry.Key );
				continue;
			}

			if ( registration.Seat != seat )
				continue;

			occupant = registration.PlayerObject.Components.Get<PlayerController>( FindMode.EverythingInSelfAndDescendants );
			connection = registration.Connection;
			if ( occupant.IsValid() && connection is not null )
				return true;

			RegisteredSeats.Remove( entry.Key );
			return false;
		}

		return false;
	}

	public static void WithoutCooldown( PlayerController player, Action action )
	{
		var ownerId = player.Network?.Owner?.Id ?? Guid.Empty;
		if ( ownerId == Guid.Empty )
		{
			action();
			return;
		}

		CooldownBypass.Add( ownerId );
		try
		{
			action();
		}
		finally
		{
			CooldownBypass.Remove( ownerId );
			SetCooldown( ownerId );
		}
	}

	private static void ApplyIk( SkinnedModelRenderer renderer, string name, GameObject target )
	{
		if ( target.IsValid() && target.Active )
			renderer.SetIk( name, target.WorldTransform );
		else
			renderer.ClearIk( name );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	private void ClearPlayerSeatAnimationForEveryone( GameObject playerObject )
	{
		if ( Networking.IsHost )
			return;

		var player = playerObject.Components.Get<PlayerController>( FindMode.EverythingInSelf );
		if ( player.IsValid() )
			ClearPlayerSeatAnimation( player );
	}

	private static void ClearPlayerSeatAnimation( PlayerController player )
	{
		var renderer = player.Renderer;
		if ( !renderer.IsValid() )
			renderer = player.Components.Get<SkinnedModelRenderer>( FindMode.EverythingInSelfAndDescendants );

		if ( !renderer.IsValid() )
			return;

		renderer.ClearIk( "hand_left" );
		renderer.ClearIk( "hand_right" );
		renderer.ClearIk( "foot_left" );
		renderer.ClearIk( "foot_right" );
		renderer.Set( "sit", 0 );
		renderer.Set( "sit_offset_height", 0f );
		renderer.Set( "b_grounded", true );
	}

	public bool CanControl( Player player )
	{
		if ( !player.IsValid() || !player.Controller.IsValid() )
			return false;

		if ( Occupant == player.Controller )
			return true;

		return player.Controller.Components.Get<Seat>( FindMode.EverythingInAncestors ) == this;
	}

	public void OnControl()
	{
		if ( Input.Pressed( "use" ) )
		{
			if ( Networking.IsHost )
			{
				var occupant = Occupant;
				Log.Info( $"[VehicleSeatDebug] Host Seat.OnControl use pressed. Seat={GameObject.Name}, Occupant={GetDebugPlayerName( occupant )}." );
				if ( Vehicle is Car vehicleCar && occupant.IsValid() && occupant.GetComponent<Player>() is { } player && player.IsValid() )
				{
					vehicleCar.TryExit( player );
					Input.Clear( "use" );
					return;
				}

				ForceLeavePlayer( occupant );
			}
			else
			{
				var player = Player.FindLocalPlayer();
				Log.Info( $"[VehicleSeatDebug] Client Seat.OnControl use pressed. Seat={GameObject.Name}, LocalPlayer={player?.DisplayName ?? "null"}." );
				player?.RequestUseCurrentVehicle();
			}

			Input.Clear( "use" );
			return;
		}

		if ( IsDriver && Vehicle is Car car )
			car.OnControl();
	}

	private static string GetDebugPlayerName( PlayerController controller )
	{
		if ( !controller.IsValid() )
			return "invalid";

		return controller.GetComponent<Player>()?.DisplayName
			?? controller.Network?.Owner?.DisplayName
			?? controller.GameObject.Name
			?? "unknown";
	}

}
