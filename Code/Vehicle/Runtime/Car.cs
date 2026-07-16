using Sandbox.Npcs;
using VeloX;

namespace Sandbox.Driving;

public sealed class Car : Vehicle, IPlayerControllable, Component.ICollisionListener
{
	private const float CharacterHitMinSpeed = 180f;
	private const float CharacterHitVelocityTransfer = 0.5f;
	private const float CharacterHitMaxVelocity = 650f;
	private const float CharacterHitUpVelocityScale = 0.12f;
	private const float CharacterHitMaxUpVelocity = 120f;

	[RequireComponent, Property] public VeloXCar Controller { get; set; }
	public override VehicleController VehicleCtrl => Controller;

	[Property, Sync] public ClientInput Forward { get; set; } = new() { Action = "Forward" };
	[Property, Sync] public ClientInput Backward { get; set; } = new() { Action = "Backward" };
	[Property, Sync] public ClientInput Left { get; set; } = new() { Action = "Left" };
	[Property, Sync] public ClientInput Right { get; set; } = new() { Action = "Right" };
	[Property, Sync] public ClientInput Handbrake { get; set; } = new() { Action = "Jump" };
	[Property] public bool DampPlayerPushWhenParked { get; set; } = true;
	[Property] public float PlayerPushVelocityLimit { get; set; } = 120f;
	[Property] public float PlayerPushAngularVelocityLimit { get; set; } = 120f;
	[Property] public float PlayerPushRollbackWindow { get; set; } = 0.15f;
	[Property] public Vector3 InteractionBoundsPadding { get; set; } = new( 16f, 16f, 16f );
	[Property] public Vector3 SeatedPlayerOffset { get; set; } = Vector3.Zero;
	[Property] public float ExitSideDistance { get; set; } = 44f;
	[Property] public float ExitForwardDistance { get; set; } = 8f;
	[Property] public float ExitBackDistance { get; set; } = 0f;
	[Property] public float ExitUpOffset { get; set; } = 8f;

	[Sync( SyncFlags.FromHost )] public GameObject Seat0Occupant { get; private set; }
	[Sync( SyncFlags.FromHost )] public GameObject Seat1Occupant { get; private set; }
	[Sync( SyncFlags.FromHost )] public GameObject Seat2Occupant { get; private set; }
	[Sync( SyncFlags.FromHost )] public GameObject Seat3Occupant { get; private set; }
	[Sync( SyncFlags.FromHost )] public GameObject Seat4Occupant { get; private set; }
	[Sync( SyncFlags.FromHost )] public GameObject Seat5Occupant { get; private set; }
	[Sync( SyncFlags.FromHost )] public GameObject Seat6Occupant { get; private set; }
	[Sync( SyncFlags.FromHost )] public GameObject Seat7Occupant { get; private set; }

	private TimeSince _timeSinceControlled;
	private TimeSince _timeSincePlayerTouch = 999f;
	private Transform _lastParkedTransform;
	private bool _hasParkedTransform;
	private GameObject _interactionTarget;

	protected override void OnStart()
	{
		base.OnStart();

		if ( Seats is null || Seats.Count == 0 )
			Seats = Components.GetAll<Seat>( FindMode.EverythingInSelfAndDescendants ).ToList();

		StoreParkedTransform();
		InstallPressTargets();
	}

	protected override void OnDestroy()
	{
		if ( Networking.IsHost )
			ReleaseAllCustomOccupants();
	}

	protected override void OnFixedUpdate()
	{
		if ( !Controller.IsValid() )
			return;

		if ( IsProxy )
		{
			UpdateCustomOccupants();
			return;
		}

		CleanupInvalidCustomOccupants();
		UpdateCustomOccupants();

		if ( _timeSinceControlled > 0.25f )
			Controller.ResetInput();

		var hasDriver = Driver.IsValid();
		Controller.EngineIgnition = hasDriver;

		if ( !hasDriver )
		{
			if ( Controller is VeloXBase { LockAllWheelsWithParkingBrake: true } vehicle )
				vehicle.ApplyParkingBrake( lockAllWheels: true );
			else
				Controller.Handbrake = 1f;
		}
	}

	public bool CanControl( Player player )
	{
		return Driver.IsValid() && Driver.GetComponent<Player>() == player;
	}

	public void OnControl()
	{
		if ( !Controller.IsValid() )
			return;

		_timeSinceControlled = 0;
		Controller.Throttle = Forward.GetAnalog();
		Controller.Brakes = Backward.GetAnalog();
		Controller.SteeringAngle = (Left.GetAnalog() - Right.GetAnalog()).Clamp( -1f, 1f );
		Controller.Handbrake = Handbrake.GetAnalog();

		if ( Controller is VeloXCar car )
		{
			if ( Controller.Throttle > 0f || Controller.Brakes > 0f )
				car.ReleaseParkingBrakeLock();

			car.FullSteer = Handbrake.Down();
		}
	}

	public void ApplyExitParkingBrake()
	{
		if ( Controller is VeloXBase vehicle )
			vehicle.ApplyParkingBrake( stopWheelSpin: true, lockAllWheels: true );
	}

	public override PlayerController Driver => GetCustomOccupantController( GetSeatIndex( DriverSeat ) );

	public override Seat FindOpenSeat()
	{
		var seats = GetRuntimeSeats();
		for ( var i = 0; i < seats.Count; i++ )
		{
			if ( !IsSeatOccupied( i, seats[i] ) )
				return seats[i];
		}

		return null;
	}

	public override Seat FindOpenSeatNear( Vector3 position )
	{
		return GetRuntimeSeats()
			.Select( (seat, index) => new { Seat = seat, Index = index } )
			.Where( x => !IsSeatOccupied( x.Index, x.Seat ) )
			.OrderBy( x => x.Seat.WorldPosition.DistanceSquared( position ) )
			.Select( x => x.Seat )
			.FirstOrDefault();
	}

	public override Seat GetSeatFor( PlayerController controller )
	{
		if ( !controller.IsValid() )
			return null;

		var seats = GetRuntimeSeats();
		for ( var i = 0; i < seats.Count; i++ )
		{
			if ( GetCustomOccupantController( i ) == controller )
				return seats[i];
		}

		return null;
	}

	public bool TryEnter( Player player )
	{
		if ( !Networking.IsHost || !player.IsValid() || !player.Controller.IsValid() )
			return false;

		if ( DoorsLocked || TryGetSeatedCar( player.Controller, out _, out _ ) )
			return false;

		var seat = FindOpenSeatNear( player.Controller.WorldPosition );
		var seatIndex = GetSeatIndex( seat );
		if ( !seat.IsValid() || seatIndex < 0 )
			return false;

		if ( !seat.TryEnter( player.Controller ) )
			return false;

		SetSeatOccupant( seatIndex, player.GameObject );
		SetPlayerVehicleState( player, seat, seated: true );
		return true;
	}

	public bool TryExit( Player player )
	{
		if ( !Networking.IsHost || !player.IsValid() || !player.Controller.IsValid() )
			return false;

		if ( !TryGetSeatIndex( player.Controller, out var seatIndex ) )
			return false;

		return ForceExitFromSeat( player, seatIndex, setCooldown: true );
	}

	public bool TryMoveSeat( Player player, int targetSeatIndex, bool ejectPassenger )
	{
		if ( !Networking.IsHost || !player.IsValid() || !player.Controller.IsValid() )
			return false;

		var seats = GetRuntimeSeats();
		if ( targetSeatIndex < 0 || targetSeatIndex >= seats.Count )
			return false;

		if ( !TryGetSeatIndex( player.Controller, out var currentSeatIndex ) )
			return false;

		if ( currentSeatIndex == targetSeatIndex )
			return false;

		var currentSeat = seats[currentSeatIndex];
		var targetSeat = seats[targetSeatIndex];
		if ( !currentSeat.IsValid() || !targetSeat.IsValid() )
			return false;

		if ( ejectPassenger )
		{
			if ( !currentSeat.IsDriver || targetSeat.IsDriver )
				return false;

			var targetController = GetCustomOccupantController( targetSeatIndex );
			var targetPlayer = targetController.IsValid() ? targetController.GetComponent<Player>() : null;
			return targetPlayer.IsValid() && ForceExitFromSeat( targetPlayer, targetSeatIndex, setCooldown: true );
		}

		if ( DoorsLocked || IsSeatOccupied( targetSeatIndex, targetSeat ) )
			return false;

		var moved = false;
		Seat.WithoutCooldown( player.Controller, () =>
		{
			SetSeatOccupant( currentSeatIndex, null );
			currentSeat.Eject( player.Controller );
			currentSeat.ClearVehicleOccupant( player.Controller );

			if ( targetSeat.TryEnter( player.Controller ) )
			{
				SetSeatOccupant( targetSeatIndex, player.GameObject );
				SetPlayerVehicleState( player, targetSeat, seated: true );
				moved = true;
				return;
			}

			if ( currentSeat.TryEnter( player.Controller ) )
			{
				SetSeatOccupant( currentSeatIndex, player.GameObject );
				SetPlayerVehicleState( player, currentSeat, seated: true );
			}
		} );

		return moved;
	}

	private bool ForceExitFromSeat( Player player, int seatIndex, bool setCooldown )
	{
		if ( !Networking.IsHost || !player.IsValid() || !player.Controller.IsValid() )
			return false;

		var seats = GetRuntimeSeats();
		var seat = seatIndex < seats.Count ? seats[seatIndex] : null;
		var exitTransform = GetExitTransform( seat );

		if ( seat.IsValid() && (seat.Occupant == player.Controller || seat.TrackedOccupant == player.Controller) )
		{
			if ( player.IsLocalPlayer )
				seat.ForceLocalClientLeaveAt( player, exitTransform.Position, exitTransform.Rotation );

			seat.Eject( player.Controller );
			seat.ClearVehicleOccupant( player.Controller );
		}

		SetSeatOccupant( seatIndex, null );

		player.WorldPosition = exitTransform.Position;
		player.Controller.WorldPosition = exitTransform.Position;
		player.WorldRotation = exitTransform.Rotation;
		player.Controller.EyeAngles = exitTransform.Rotation.Angles();
		SetPlayerVehicleState( player, seat, seated: false, enableCollider: false );

		if ( player.Controller.Body.IsValid() )
		{
			player.Controller.Body.Velocity = Vector3.Zero;
			player.Controller.Body.AngularVelocity = Vector3.Zero;
		}

		if ( Controller.Body.IsValid() )
		{
			Controller.Body.Velocity = Vector3.Zero;
			Controller.Body.AngularVelocity = Vector3.Zero;
		}

		EnablePlayerColliderAfterExit( player, exitTransform );

		if ( seat.IsValid() )
			seat.ForceLocalClientLeaveFromServer( player, exitTransform );

		if ( seat.IsValid() && seat.IsDriver && Controller.Handbrake > 0.5f )
			ApplyExitParkingBrake();

		return true;
	}

	public static bool TryExitAny( Player player )
	{
		if ( !player.IsValid() || !player.Controller.IsValid() || Game.ActiveScene is null )
			return false;

		foreach ( var car in Game.ActiveScene.GetAllComponents<Car>() )
		{
			if ( car.IsValid() && car.TryGetSeatIndex( player.Controller, out _ ) )
				return car.TryExit( player );
		}

		return false;
	}

	public static bool TryGetSeatedCar( PlayerController controller, out Car car, out Seat seat )
	{
		car = null;
		seat = null;

		if ( !controller.IsValid() || Game.ActiveScene is null )
			return false;

		foreach ( var candidate in Game.ActiveScene.GetAllComponents<Car>() )
		{
			if ( !candidate.IsValid() || !candidate.TryGetSeatIndex( controller, out var seatIndex ) )
				continue;

			car = candidate;
			var seats = candidate.GetRuntimeSeats();
			seat = seatIndex < seats.Count ? seats[seatIndex] : null;
			return true;
		}

		return false;
	}

	private void UpdateCustomOccupants()
	{
		var seats = GetRuntimeSeats();
		for ( var i = 0; i < seats.Count && i < 8; i++ )
		{
			var controller = GetCustomOccupantController( i );
			var player = controller.IsValid() ? controller.GetComponent<Player>() : null;
			if ( !player.IsValid() )
				continue;

			SetPlayerVehicleState( player, seats[i], seated: true );
			if ( IsBaseChairSeated( controller, seats[i] ) )
				continue;

			SnapPlayerToSeat( player, seats[i] );
		}
	}

	private void CleanupInvalidCustomOccupants()
	{
		for ( var i = 0; i < 8; i++ )
		{
			var occupant = GetSeatOccupant( i );
			if ( occupant.IsValid() && occupant.Components.Get<PlayerController>( FindMode.EverythingInSelfAndDescendants ).IsValid() )
				continue;

			SetSeatOccupant( i, null );
		}
	}

	private void ReleaseAllCustomOccupants()
	{
		for ( var i = 0; i < 8; i++ )
		{
			var controller = GetCustomOccupantController( i );
			var player = controller.IsValid() ? controller.GetComponent<Player>() : null;
			if ( player.IsValid() )
			{
				SetPlayerVehicleState( player, null, seated: false );
				player.WorldPosition = WorldPosition + WorldRotation.Right * ExitSideDistance + Vector3.Up * ExitUpOffset;
				player.Controller.WorldPosition = player.WorldPosition;
			}

			SetSeatOccupant( i, null );
		}
	}

	private void SnapPlayerToSeat( Player player, Seat seat )
	{
		if ( !player.IsValid() || !player.Controller.IsValid() || !seat.IsValid() )
			return;

		var transform = seat.WorldTransform;
		var position = transform.Position + transform.Rotation * SeatedPlayerOffset;
		player.WorldPosition = position;
		player.Controller.WorldPosition = position;
		player.WorldRotation = transform.Rotation;
		player.Controller.EyeAngles = transform.Rotation.Angles();

		if ( player.Controller.Body.IsValid() )
		{
			player.Controller.Body.Velocity = Vector3.Zero;
			player.Controller.Body.AngularVelocity = Vector3.Zero;
		}

		if ( Controller.IsValid() && Controller.Body.IsValid() )
		{
			Controller.Body.Velocity = Vector3.Zero;
			Controller.Body.AngularVelocity = Vector3.Zero;
		}
	}

	private async void EnablePlayerColliderAfterExit( Player player, Transform exitTransform )
	{
		await Task.Delay( 200 );

		if ( !Networking.IsHost || !player.IsValid() || !player.Controller.IsValid() )
			return;

		player.WorldPosition = exitTransform.Position;
		player.Controller.WorldPosition = exitTransform.Position;
		player.WorldRotation = exitTransform.Rotation;
		player.Controller.EyeAngles = exitTransform.Rotation.Angles();

		var collider = player.Controller.Components.Get<Collider>( FindMode.EverythingInSelfAndDescendants );
		if ( collider.IsValid() )
			collider.Enabled = true;

		player.Controller.UseInputControls = true;
		player.Controller.WishVelocity = Vector3.Zero;
		if ( player.Controller.Body.IsValid() )
		{
			player.Controller.Body.Velocity = Vector3.Zero;
			player.Controller.Body.AngularVelocity = Vector3.Zero;
		}
	}

	private void SetPlayerVehicleState( Player player, Seat seat, bool seated, bool enableCollider = true )
	{
		var controller = player.Controller;
		if ( !controller.IsValid() )
			return;

		controller.UseInputControls = !seated;
		controller.WishVelocity = Vector3.Zero;

		var collider = controller.Components.Get<Collider>( FindMode.EverythingInSelfAndDescendants );
		if ( collider.IsValid() )
			collider.Enabled = !seated && enableCollider;

		var renderer = controller.Renderer;
		if ( renderer.IsValid() )
		{
			if ( seated && seat.IsValid() )
				seat.UpdatePlayerAnimator( controller, renderer );
			else
				ClearPlayerSeatAnimation( renderer );
		}
	}

	private static void ClearPlayerSeatAnimation( SkinnedModelRenderer renderer )
	{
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

	private Transform GetExitTransform( Seat seat )
	{
		if ( !seat.IsValid() )
			return new Transform( WorldPosition + WorldRotation.Right * ExitSideDistance + Vector3.Up * ExitUpOffset, WorldRotation );

		var side = GetSeatExitSide( seat );
		var desired = seat.WorldPosition
			+ side * ExitSideDistance
			+ WorldRotation.Forward * ExitForwardDistance
			+ WorldRotation.Backward * ExitBackDistance
			+ Vector3.Up * 40f;
		var trace = Scene.Trace.Ray( desired + Vector3.Up * 48f, desired + Vector3.Down * 112f )
			.WithoutTags( "player" )
			.IgnoreGameObjectHierarchy( GameObject.Root )
			.Run();

		var position = trace.Hit ? trace.HitPosition + Vector3.Up * ExitUpOffset : desired;
		var rotation = Rotation.LookAt( -side.WithZ( 0 ).Normal, Vector3.Up );
		return new Transform( position, rotation );
	}

	private Vector3 GetSeatExitSide( Seat seat )
	{
		var vehicleLocalSeat = WorldTransform.PointToLocal( seat.WorldPosition );
		var vehicleLocalCenter = WorldTransform.PointToLocal( GameObject.GetBounds().Center );
		return vehicleLocalSeat.y >= vehicleLocalCenter.y
			? WorldRotation.Left
			: WorldRotation.Right;
	}

	private IReadOnlyList<Seat> GetRuntimeSeats()
	{
		if ( Seats is null || Seats.Count == 0 || Seats.Any( x => !x.IsValid() ) )
			Seats = Components.GetAll<Seat>( FindMode.EverythingInSelfAndDescendants ).ToList();

		return GetOrderedSeats().Take( 8 ).ToList();
	}

	private int GetSeatIndex( Seat seat )
	{
		if ( !seat.IsValid() )
			return -1;

		var seats = GetRuntimeSeats();
		for ( var i = 0; i < seats.Count; i++ )
		{
			if ( seats[i] == seat )
				return i;
		}

		return -1;
	}

	private bool TryGetSeatIndex( PlayerController controller, out int seatIndex )
	{
		seatIndex = -1;
		if ( !controller.IsValid() )
			return false;

		for ( var i = 0; i < 8; i++ )
		{
			if ( GetCustomOccupantController( i ) != controller )
				continue;

			seatIndex = i;
			return true;
		}

		return false;
	}

	private bool IsSeatOccupied( int index, Seat seat )
	{
		return GetCustomOccupantController( index ).IsValid()
			|| seat.IsValid() && seat.IsOccupied;
	}

	private PlayerController GetCustomOccupantController( int index )
	{
		var occupant = GetSeatOccupant( index );
		return occupant.IsValid()
			? occupant.Components.Get<PlayerController>( FindMode.EverythingInSelfAndDescendants )
			: null;
	}

	private GameObject GetSeatOccupant( int index )
	{
		return index switch
		{
			0 => Seat0Occupant,
			1 => Seat1Occupant,
			2 => Seat2Occupant,
			3 => Seat3Occupant,
			4 => Seat4Occupant,
			5 => Seat5Occupant,
			6 => Seat6Occupant,
			7 => Seat7Occupant,
			_ => null
		};
	}

	private void SetSeatOccupant( int index, GameObject occupant )
	{
		switch ( index )
		{
			case 0:
				Seat0Occupant = occupant;
				break;
			case 1:
				Seat1Occupant = occupant;
				break;
			case 2:
				Seat2Occupant = occupant;
				break;
			case 3:
				Seat3Occupant = occupant;
				break;
			case 4:
				Seat4Occupant = occupant;
				break;
			case 5:
				Seat5Occupant = occupant;
				break;
			case 6:
				Seat6Occupant = occupant;
				break;
			case 7:
				Seat7Occupant = occupant;
				break;
		}
	}

	private void GuardParkedAgainstPlayerPush( bool hasDriver )
	{
		if ( !Controller.Body.IsValid() )
			return;

		if ( hasDriver || !DampPlayerPushWhenParked )
		{
			Controller.Body.Sleeping = false;
			StoreParkedTransform();
			return;
		}

		if ( Controller.Body.Tags.Has( "physgun_held" ) )
		{
			StoreParkedTransform();
			return;
		}

		var playerTouching = _timeSincePlayerTouch < PlayerPushRollbackWindow;
		var lowVelocityPush = Controller.Body.Velocity.Length < PlayerPushVelocityLimit;
		var lowAngularPush = Controller.Body.AngularVelocity.Length < PlayerPushAngularVelocityLimit;

		if ( !playerTouching || !lowVelocityPush || !lowAngularPush )
		{
			StoreParkedTransform();
			return;
		}

		if ( _hasParkedTransform )
			Controller.Body.WorldTransform = _lastParkedTransform;

		Controller.Body.Velocity = Vector3.Zero;
		Controller.Body.AngularVelocity = Vector3.Zero;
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

	private void StoreParkedTransform()
	{
		if ( !Controller.IsValid() || !Controller.Body.IsValid() )
			return;

		_lastParkedTransform = Controller.Body.WorldTransform;
		_hasParkedTransform = true;
	}

	void Component.ICollisionListener.OnCollisionStart( Collision collision )
	{
		HandleCharacterImpact( collision );
		TrackPlayerTouch( collision );
	}

	void Component.ICollisionListener.OnCollisionUpdate( Collision collision )
	{
		TrackPlayerTouch( collision );
	}

	void Component.ICollisionListener.OnCollisionStop( CollisionStop collision )
	{
	}

	private void TrackPlayerTouch( Collision collision )
	{
		if ( !Driver.IsValid() && IsPlayerCollision( collision.Other.GameObject ) )
			_timeSincePlayerTouch = 0;
	}

	private void HandleCharacterImpact( Collision collision )
	{
		if ( !Networking.IsHost || !Controller.IsValid() || !Controller.Body.IsValid() )
			return;

		var vehicleVelocity = Controller.Body.Velocity;
		var vehicleSpeed = vehicleVelocity.Length;
		if ( vehicleSpeed < CharacterHitMinSpeed )
			return;

		if ( !TryGetCharacterBody( collision.Other.GameObject, out var body, out var isNpc ) )
			return;

		var impactRoot = body.GameObject.Root;
		impactRoot.GetOrAddComponent<VehicleImpactMemory>().Record( vehicleVelocity, Controller.Body.WorldPosition );

		if ( isNpc )
			body.MotionEnabled = true;

		var direction = vehicleVelocity.WithZ( 0f );
		if ( direction.LengthSquared < 1f )
			direction = (body.WorldPosition - Controller.Body.WorldPosition).WithZ( 0f );

		if ( direction.LengthSquared < 1f )
			return;

		var horizontalVelocity = direction.Normal * Math.Min( vehicleSpeed * CharacterHitVelocityTransfer, CharacterHitMaxVelocity );
		var upVelocity = Vector3.Up * Math.Min( vehicleSpeed * CharacterHitUpVelocityScale, CharacterHitMaxUpVelocity );
		body.Velocity += horizontalVelocity + upVelocity;
	}

	private static bool TryGetCharacterBody( GameObject other, out Rigidbody body, out bool isNpc )
	{
		body = null;
		isNpc = false;

		if ( !other.IsValid() )
			return false;

		var npc = other.Components.Get<Npc>( FindMode.EverythingInSelfAndAncestors );
		if ( npc.IsValid() )
		{
			body = npc.GetComponent<Rigidbody>();
			isNpc = true;
			return body.IsValid();
		}

		var playerController = other.Components.Get<PlayerController>( FindMode.EverythingInSelfAndAncestors );
		if ( playerController.IsValid() && playerController.Body.IsValid() )
		{
			body = playerController.Body;
			return true;
		}

		return false;
	}

	private static bool IsPlayerCollision( GameObject other )
	{
		if ( !other.IsValid() )
			return false;

		if ( other.Tags.Has( "player" ) || other.Tags.Has( "playercontroller" ) )
			return true;

		return other.Components.Get<PlayerController>( FindMode.EverythingInSelfAndAncestors ).IsValid();
	}

	public void InstallPressTargets()
	{
		if ( !Components.Get<CarPressTarget>( FindMode.EverythingInSelf ).IsValid() )
			Components.Create<CarPressTarget>();

		EnsureInteractionTarget();

		foreach ( var child in GameObject.GetAllObjects( true ) )
		{
			if ( child == GameObject )
				continue;

			if ( !child.Components.Get<Collider>().IsValid()
				&& !child.Components.Get<ModelRenderer>().IsValid()
				&& !child.Components.Get<SkinnedModelRenderer>().IsValid() )
				continue;

			if ( !child.Components.Get<CarPressTarget>().IsValid() )
				child.Components.Create<CarPressTarget>();
		}
	}

	private static bool IsBaseChairSeated( PlayerController controller, Seat seat )
	{
		if ( !controller.IsValid() || !seat.IsValid() )
			return false;

		if ( seat.Occupant == controller || seat.GetOccupant() == controller )
			return true;

		return controller.Components.Get<BaseChair>( FindMode.EverythingInAncestors ) == seat;
	}

	private void EnsureInteractionTarget()
	{
		if ( !Controller.IsValid() || !Controller.Collider.IsValid() )
			return;

		if ( !_interactionTarget.IsValid() )
		{
			_interactionTarget = new GameObject( true, "vehicle_interaction" );
			_interactionTarget.Parent = Controller.Collider.GameObject;
			_interactionTarget.LocalTransform = new Transform( Vector3.Zero, Rotation.Identity );
			_interactionTarget.Tags.Add( "vehicle_interaction" );
		}

		var collider = _interactionTarget.Components.Get<BoxCollider>( FindMode.EverythingInSelf );
		if ( !collider.IsValid() )
			collider = _interactionTarget.Components.Create<BoxCollider>();

		var bounds = Controller.Collider.LocalBounds;
		collider.IsTrigger = true;
		collider.Center = bounds.Center;
		collider.Scale = bounds.Size + InteractionBoundsPadding;

		if ( !_interactionTarget.Components.Get<CarPressTarget>( FindMode.EverythingInSelf ).IsValid() )
			_interactionTarget.Components.Create<CarPressTarget>();
	}

}
