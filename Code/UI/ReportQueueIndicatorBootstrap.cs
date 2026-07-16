public sealed class ReportQueueIndicatorBootstrap : GameObjectSystem<ReportQueueIndicatorBootstrap>
{
	public ReportQueueIndicatorBootstrap( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 100, EnsurePanel, "Ensure report queue indicator" );
	}

	void EnsurePanel()
	{
		ReportQueueIndicator.Ensure( Scene );
	}
}
