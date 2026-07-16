namespace Sandbox;

public sealed class RoleplayInventoryPanelBootstrap : GameObjectSystem<RoleplayInventoryPanelBootstrap>
{
	public RoleplayInventoryPanelBootstrap( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 100, EnsurePanel, "Ensure roleplay inventory panel" );
	}

	void EnsurePanel()
	{
		if ( Scene.Get<RoleplayInventoryPanel>() is not null )
			return;

		RoleplayInventoryPanel.Ensure( Scene );
	}
}
