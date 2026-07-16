namespace Sandbox.UI;

public sealed class WeedDealerMenuBootstrap : GameObjectSystem<WeedDealerMenuBootstrap>
{
	public WeedDealerMenuBootstrap( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 100, EnsurePanel, "Ensure weed dealer menu" );
	}

	private void EnsurePanel()
	{
		WeedDealerMenu.Ensure( Scene );
	}
}
