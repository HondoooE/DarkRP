public sealed class TabletBootstrap : GameObjectSystem<TabletBootstrap>
{
	public TabletBootstrap( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 100, EnsureTablet, "Ensure tablet" );
	}

	void EnsureTablet()
	{
		Tablet.Ensure( Scene );
	}
}
