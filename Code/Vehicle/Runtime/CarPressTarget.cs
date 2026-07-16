namespace Sandbox.Driving;

public sealed class CarPressTarget : Component, Component.IPressable
{
	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e )
	{
		var car = FindCar();
		if ( !car.IsValid() )
			return default;

		var controller = GetPlayerController( e.Source );
		if ( Car.TryGetSeatedCar( controller, out _, out _ ) )
			return default;

		return new IPressable.Tooltip( "Vehicle", "directions_car", "Enter" );
	}

	bool IPressable.CanPress( IPressable.Event e )
	{
		var car = FindCar();
		var controller = GetPlayerController( e.Source );
		if ( !car.IsValid() || !controller.IsValid() )
			return false;

		if ( Car.TryGetSeatedCar( controller, out var seatedCar, out _ ) )
			return seatedCar == car;

		var player = controller.GetComponent<Player>();
		return player.IsValid()
			&& player.CanInteractWithVehicle( car )
			&& !car.DoorsLocked
			&& car.FindOpenSeatNear( controller.WorldPosition ).IsValid();
	}

	bool IPressable.Press( IPressable.Event e )
	{
		var car = FindCar();
		var controller = GetPlayerController( e.Source );
		var player = controller.IsValid() ? controller.GetComponent<Player>() : null;
		if ( !car.IsValid() || !player.IsValid() )
		{
			Log.Warning( $"[PressableDebug] CarPressTarget Press failed: invalid car or player. Target={GameObject.Name}." );
			return false;
		}

		if ( Car.TryGetSeatedCar( controller, out var seatedCar, out _ ) )
			return seatedCar == car && car.TryExit( player );

		return player.CanInteractWithVehicle( car ) && car.TryEnter( player );
	}

	private Car FindCar()
	{
		return Components.Get<Car>( FindMode.EverythingInSelfAndAncestors );
	}

	private static PlayerController GetPlayerController( Component source )
	{
		if ( source is PlayerController controller && controller.IsValid() )
			return controller;

		if ( source.IsValid() )
			return source.Components.Get<PlayerController>( FindMode.EverythingInSelfAndAncestors );

		return null;
	}
}
