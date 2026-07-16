public sealed class CarDealerBinder : GameObjectSystem<CarDealerBinder>
{
	bool HasBound;

	public CarDealerBinder( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 20, BindDealers, "Bind car dealers" );
	}

	void BindDealers()
	{
		if ( HasBound )
			return;

		var dealers = Scene.GetAllObjects( true )
			.Where( x => string.Equals( x.Name, "cardealer", StringComparison.OrdinalIgnoreCase ) )
			.ToArray();

		if ( dealers.Length == 0 )
			return;

		foreach ( var dealer in dealers )
		{
			if ( dealer.Components.Get<CarDealer>( FindMode.EverythingInSelf ).IsValid() )
				continue;

			dealer.Components.Create<CarDealer>();
		}

		HasBound = true;
	}
}
