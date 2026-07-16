using Sandbox.UI;

[Icon( "texture" )]
[Title( "#tool.name.material" )]
[ClassName( "material" )]
[Group( "#tool.group.render" )]
public sealed class MaterialTool : ToolMode
{
	[Property]
	public string SelectedMaterial { get; set; } = "materials/default/default.vmat";

	public override string Description => "#tool.hint.material.description";

	protected override void OnStart()
	{
		base.OnStart();

		RegisterAction( ToolInput.Primary, () => "#tool.hint.material.apply", OnApply );
		RegisterAction( ToolInput.Secondary, () => "#tool.hint.material.pick", OnPick );
		RegisterAction( ToolInput.Reload, () => "#tool.hint.material.reset", OnReset );
	}

	void OnApply()
	{
		var select = TraceSelect();

		IsValidState = select.IsValid() && !select.IsWorld && !select.IsPlayer && !string.IsNullOrWhiteSpace( SelectedMaterial );
		if ( !IsValidState ) return;

		ApplyMaterial( select.GameObject, SelectedMaterial );
		ShootEffects( select );
	}

	void OnPick()
	{
		var select = TraceSelect();

		IsValidState = select.IsValid() && !select.IsWorld && !select.IsPlayer;
		if ( !IsValidState ) return;

		var renderer = GetTargetRenderers( select.GameObject ).FirstOrDefault();
		if ( !renderer.IsValid() ) return;

		var material = renderer.Materials.Count > 0
			? renderer.Materials.HasOverride( 0 ) ? renderer.Materials.GetOverride( 0 ) : renderer.Materials.GetOriginal( 0 )
			: null;

		if ( material.IsValid() )
			SelectedMaterial = material.ResourcePath;
	}

	void OnReset()
	{
		var select = TraceSelect();

		IsValidState = select.IsValid() && !select.IsWorld && !select.IsPlayer;
		if ( !IsValidState ) return;

		ClearMaterial( select.GameObject );
		ShootEffects( select );
	}

	[Rpc.Host]
	private async void ApplyMaterial( GameObject go, string materialPath )
	{
		if ( !go.IsValid() ) return;
		if ( !CanUseToolOn( go ) ) return;
		if ( string.IsNullOrWhiteSpace( materialPath ) ) return;
		if ( !TryUseToolActionCooldown() ) return;

		var material = Material.Load( materialPath );
		material ??= await Cloud.Load<Material>( materialPath );

		if ( !material.IsValid() ) return;
		if ( !go.IsValid() ) return;
		if ( !CanUseToolOn( go ) ) return;

		foreach ( var renderer in GetTargetRenderers( go ) )
		{
			for ( var i = 0; i < renderer.Materials.Count; i++ )
			{
				renderer.Materials.SetOverride( i, material );
			}

			renderer.GameObject.Network?.Refresh();
		}
	}

	[Rpc.Host]
	private void ClearMaterial( GameObject go )
	{
		if ( !go.IsValid() ) return;
		if ( !CanUseToolOn( go ) ) return;
		if ( !TryUseToolActionCooldown() ) return;

		foreach ( var renderer in GetTargetRenderers( go ) )
		{
			for ( var i = 0; i < renderer.Materials.Count; i++ )
			{
				renderer.Materials.SetOverride( i, null );
			}

			renderer.GameObject.Network?.Refresh();
		}
	}

	static IEnumerable<ModelRenderer> GetTargetRenderers( GameObject go )
	{
		if ( !go.IsValid() ) yield break;

		var root = go.Network?.RootGameObject ?? go;
		foreach ( var renderer in root.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
		{
			if ( renderer.IsValid() && renderer.Materials.Count > 0 )
				yield return renderer;
		}
	}
}
