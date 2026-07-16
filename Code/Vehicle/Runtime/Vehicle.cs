using VeloX;

namespace Sandbox.Driving;

public abstract class Vehicle : Component
{
	private static readonly string[] SeatSlotInputs = ["Slot1", "Slot2", "Slot3", "Slot4"];

	[Property] public List<Seat> Seats { get; set; } = [];
	[Property, Sync] public bool DoorsLocked { get; set; }

	public abstract VehicleController VehicleCtrl { get; }

	public Seat DriverSeat => GetOrderedSeats().FirstOrDefault( seat => seat.IsDriver )
		?? Components.GetAll<Seat>( FindMode.EverythingInSelfAndDescendants ).FirstOrDefault( seat => seat.IsDriver );

	public virtual PlayerController Driver => DriverSeat?.Occupant;

	public virtual Transform? CameraUpdate( PlayerController controller ) => null;

	public virtual Seat FindOpenSeat()
	{
		return GetOrderedSeats().FirstOrDefault( seat => !seat.IsOccupied );
	}

	public virtual Seat FindOpenSeatNear( Vector3 position )
	{
		return GetOrderedSeats()
			.Where( seat => !seat.IsOccupied )
			.OrderBy( seat => seat.WorldPosition.DistanceSquared( position ) )
			.FirstOrDefault();
	}

	protected override void OnUpdate()
	{
		if ( !Player.FindLocalPlayer().IsValid() )
			return;

		var localController = Player.FindLocalPlayer().Controller;
		if ( !localController.IsValid() )
			return;

		var currentSeat = GetSeatFor( localController );
		if ( !currentSeat.IsValid() )
			return;

		for ( var i = 0; i < SeatSlotInputs.Length; i++ )
		{
			if ( !Input.Pressed( SeatSlotInputs[i] ) )
				continue;

			var ejectPassenger = currentSeat.IsDriver && Input.Down( "Walk" ) && i > 0;
			RequestSeatSlot( i, ejectPassenger );
			break;
		}
	}

	public IReadOnlyList<Seat> GetOrderedSeats()
	{
		var seats = Seats is { Count: > 0 }
			? Seats
			: Components.GetAll<Seat>( FindMode.EverythingInSelfAndDescendants ).ToList();

		return seats
			.Where( seat => seat.IsValid() )
			.OrderByDescending( seat => seat.IsDriver )
			.ToList();
	}

	public virtual Seat GetSeatFor( PlayerController controller )
	{
		if ( !controller.IsValid() )
			return null;

		return GetOrderedSeats().FirstOrDefault( seat => seat.Occupant == controller );
	}

	[Rpc.Host]
	private void RequestSeatSlot( int seatIndex, bool ejectPassenger )
	{
		var caller = Rpc.Caller;
		if ( caller is null || seatIndex is < 0 or > 3 )
			return;

		var player = Scene.GetAllComponents<Player>().FirstOrDefault( x => x.Network.Owner == caller );
		var controller = player?.Controller;
		if ( !controller.IsValid() )
			return;

		if ( this is Car car )
		{
			car.TryMoveSeat( player, seatIndex, ejectPassenger );
			return;
		}

		var seats = GetOrderedSeats();
		if ( seatIndex >= seats.Count )
			return;

		var currentSeat = GetSeatFor( controller );
		if ( !currentSeat.IsValid() )
			return;

		var targetSeat = seats[seatIndex];
		if ( !targetSeat.IsValid() || targetSeat == currentSeat )
			return;

		if ( ejectPassenger )
		{
			if ( !currentSeat.IsDriver || targetSeat.IsDriver || !targetSeat.Occupant.IsValid() )
				return;

			targetSeat.ForceLeave();
			return;
		}

		if ( DoorsLocked || targetSeat.IsOccupied )
			return;

		Seat.WithoutCooldown( controller, () =>
		{
			currentSeat.AskToLeave( controller );
			targetSeat.TryEnter( controller );
		} );
	}

	public class LightController : Component
	{
	}
}
