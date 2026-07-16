public sealed class FinePromptPanelBootstrap : GameObjectSystem<FinePromptPanelBootstrap>
{
	public FinePromptPanelBootstrap( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 100, EnsurePanel, "Ensure fine prompt panel" );
	}

	void EnsurePanel()
	{
		if ( Scene.Get<FinePromptPanel>() is not null )
			return;

		var hud = Scene.GetAllComponents<ScreenPanel>().FirstOrDefault()?.GameObject;
		if ( !hud.IsValid() )
			return;

		var go = new GameObject( true, "Fine Prompt Panel" );
		go.Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		go.SetParent( hud );
		go.AddComponent<FinePromptPanel>();
	}
}
