public class ControlSystem : GameObjectSystem<ControlSystem>
{
	// When each chair first became occupied. Used to sort seats so the earliest occupant is in charge
	private readonly Dictionary<BaseChair, RealTimeSince> _occupiedSince = new();

	public ControlSystem( Scene scene ) : base( scene )
	{
		Listen( Stage.StartFixedUpdate, 10, OnTick, "ControlSystem" );
	}

	void OnTick()
	{
		// TODO this should be more generic, some kind of interface?
		var driven = new HashSet<GameObject>();

		foreach ( var chair in GetSortedSeats() )
		{
			var builder = new LinkedGameObjectBuilder();
			builder.AddConnected( chair.GameObject );

			// Skip if a seat occupied earlier already claimed this
			if ( builder.Objects.Any( driven.Contains ) ) continue;
			driven.UnionWith( builder.Objects );

			RunControl( chair, builder );
		}
	}

	IEnumerable<BaseChair> GetSortedSeats()
	{
		var chairs = Scene.GetAll<BaseChair>();

		foreach ( var chair in chairs )
		{
			if ( !IsOccupied( chair ) )
				_occupiedSince.Remove( chair );
			else
				_occupiedSince.TryAdd( chair, 0 );
		}

		return chairs
			.Where( IsOccupied )
			.OrderBy( GetControlPriority )
			.ThenBy( c => (float)_occupiedSince.GetValueOrDefault( c, default ) );
	}

	private static int GetControlPriority( BaseChair chair )
	{
		return chair is Sandbox.Driving.Seat { IsDriver: true } ? 0 : 1;
	}

	void RunControl( BaseChair chair, LinkedGameObjectBuilder builder )
	{
		var controller = GetOccupant( chair );
		if ( !controller.IsValid() ) return;

		var player = controller.GetComponent<Player>();
		if ( !player.IsValid() ) return;

		using var scope = ClientInput.PushScope( player );

		foreach ( var o in builder.Objects )
		{
			foreach ( var controllable in o.GetComponentsInChildren<IPlayerControllable>() )
			{
				if ( controllable is null ) continue;
				if ( !controllable.CanControl( player ) ) continue;

				controllable.OnControl();
			}
		}
	}

	private static bool IsOccupied( BaseChair chair )
	{
		if ( !chair.IsValid() )
			return false;

		if ( chair.IsOccupied )
			return true;

		return chair is Sandbox.Driving.Seat seat && seat.TrackedOccupant.IsValid();
	}

	private static PlayerController GetOccupant( BaseChair chair )
	{
		if ( chair is Sandbox.Driving.Seat seat )
			return seat.Occupant;

		return chair.GetOccupant();
	}
}
