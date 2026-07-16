namespace Sandbox.Driving;

public sealed class VehicleUseSystem : GameObjectSystem<VehicleUseSystem>
{
	private const float TraceDistance = 85f;
	private const float UseDistance = 45f;
	private const float UseRadius = 8f;

	public VehicleUseSystem( Scene scene ) : base( scene )
	{
		Listen( Stage.StartFixedUpdate, -5, OnTick, "VehicleUseSystem" );
	}

	private void OnTick()
	{
		// Vehicle use is handled explicitly through Player.RequestUseLookedVehicle.
		// Polling connection input here can double-consume use presses and eject clients unexpectedly.
	}

	[ConCmd( "rp_vehicle_use", ConVarFlags.Server, Help = "Enter or leave the vehicle you are using." )]
	public static void UseVehicleCommand( Connection source )
	{
		if ( source is null || Game.ActiveScene is null )
		{
			Log.Warning( "[VehicleSeatDebug] rp_vehicle_use rejected: missing source or scene." );
			return;
		}

		var player = Player.FindForConnection( source );
		if ( !player.IsValid() )
		{
			Log.Warning( $"[VehicleSeatDebug] rp_vehicle_use rejected: no player for {source.DisplayName}." );
			return;
		}

		if ( Car.TryExitAny( player ) )
		{
			Log.Info( $"[VehicleSeatDebug] rp_vehicle_use exited vehicle for {player.DisplayName}." );
			return;
		}

		var system = Game.ActiveScene.Get<VehicleUseSystem>();
		if ( system is not null && system.TryFindLookedCar( player, out var car ) )
		{
			Log.Info( $"[VehicleSeatDebug] rp_vehicle_use entering {car.GameObject.Name} for {player.DisplayName}." );
			car.TryEnter( player );
			return;
		}

		Log.Warning( $"[VehicleSeatDebug] rp_vehicle_use found no usable vehicle for {player.DisplayName}." );
	}

	private bool TryFindLookedCar( Player player, out Car car )
	{
		car = null;

		if ( TryTraceCar( player, 0f, out car )
			|| TryTraceCar( player, UseRadius, out car ) )
			return car.IsValid();

		return false;
	}

	private bool TryTraceCar( Player player, float radius, out Car car )
	{
		car = null;

		var trace = Scene.Trace.Ray( player.EyeTransform.ForwardRay, TraceDistance )
			.IgnoreGameObjectHierarchy( player.GameObject )
			.WithoutTags( "player" );

		if ( radius > 0f )
			trace = trace.Radius( radius );

		var result = trace.Run();
		if ( !result.Hit )
			return false;

		car = FindCar( result.GameObject );
		return car.IsValid() && CanUseCar( player, car );
	}

	private static bool CanUseCar( Player player, Car car )
	{
		if ( !player.IsValid() || !player.Controller.IsValid() || !car.IsValid() || car.DoorsLocked )
			return false;

		if ( !car.FindOpenSeatNear( player.Controller.WorldPosition ).IsValid() )
			return false;

		var bounds = car.GameObject.GetBounds();
		var playerPosition = player.Controller.WorldPosition + Vector3.Up * 36f;
		return bounds.ClosestPoint( playerPosition ).Distance( playerPosition ) <= UseDistance;
	}

	private static Car FindCar( GameObject gameObject )
	{
		for ( var current = gameObject; current.IsValid(); current = current.Parent )
		{
			var car = current.Components.Get<Car>( FindMode.EverythingInSelf );
			if ( car.IsValid() )
				return car;
		}

		return null;
	}
}
