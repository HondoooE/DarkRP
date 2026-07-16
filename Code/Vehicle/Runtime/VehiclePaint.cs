using Sandbox.Driving;

public sealed class VehiclePaint : Component
{
	[Property, Sync( SyncFlags.FromHost ), ClientEditable, Change( nameof( OnBodyColorChanged ) )]
	public Color BodyColor { get; set; } = Color.White;

	protected override void OnStart()
	{
		Apply();
	}

	void OnBodyColorChanged( Color oldValue, Color newValue )
	{
		Apply();
	}

	public void Apply()
	{
		ApplyBodyTint( GameObject, BodyColor );
	}

	public static void ApplyBodyTint( GameObject go, Color tint )
	{
		if ( !go.IsValid() )
			return;

		var applied = false;

		foreach ( var controller in go.Components.GetAll<VeloX.VeloXCar>( FindMode.EverythingInSelfAndDescendants ) )
		{
			if ( !controller.IsValid() || !controller.Collider.IsValid() )
				continue;

			foreach ( var renderer in controller.Collider.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
			{
				ApplyRendererTint( renderer, tint );
				applied = true;
			}
		}

		foreach ( var renderer in go.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
		{
			if ( applied && !ShouldTintRenderer( renderer ) )
				continue;

			if ( ShouldTintRenderer( renderer ) )
				ApplyRendererTint( renderer, tint );
		}
	}

	static void ApplyRendererTint( ModelRenderer renderer, Color tint )
	{
		if ( !renderer.IsValid() )
			return;

		var solidTint = tint.WithAlpha( 1f );
		renderer.Tint = solidTint;
		renderer.Attributes.Set( "Tint", solidTint );
		renderer.Attributes.Set( "Color", solidTint );

		if ( renderer.SceneObject is not null )
			renderer.SceneObject.Batchable = false;
	}

	static bool ShouldTintRenderer( ModelRenderer renderer )
	{
		if ( !renderer.IsValid() )
			return false;

		for ( var current = renderer.GameObject; current.IsValid(); current = current.Parent )
		{
			if ( string.Equals( current.Name, "Body", StringComparison.OrdinalIgnoreCase ) )
				return true;

			if ( string.Equals( current.Name, "Plates", StringComparison.OrdinalIgnoreCase )
				|| current.Name.Contains( "wheel", StringComparison.OrdinalIgnoreCase ) )
				return false;
		}

		return false;
	}
}
