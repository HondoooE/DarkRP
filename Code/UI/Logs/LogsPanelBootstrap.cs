public sealed class LogsPanelBootstrap : GameObjectSystem<LogsPanelBootstrap>
{
	public LogsPanelBootstrap( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 100, EnsurePanel, "Ensure logs panel" );
	}

	void EnsurePanel()
	{
		LogsPanel.Ensure( Scene );
	}
}
