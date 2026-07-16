using Sandbox.UI;

[Icon( "text_fields" )]
[Title( "#tool.name.textscreen" )]
[ClassName( "textscreen" )]
[Group( "#tool.group.render" )]
public sealed class TextScreenTool : ToolMode
{
	[Property, Sync, TextArea, Title( "Text" )]
	public string Text { get; set; } = "Text Screen";

	[Property, Sync, Title( "Color" )]
	public Color TextColor { get; set; } = Color.White;

	[Property, Sync, Range( TextScreen.MinScale, TextScreen.MaxScale ), Title( "Size" )]
	public float Size { get; set; } = TextScreen.DefaultRenderScale;

	public override string Description => "#tool.hint.textscreen.description";

	protected override void OnStart()
	{
		base.OnStart();

		RegisterAction( ToolInput.Primary, () => "#tool.hint.textscreen.place", OnPlace );
	}

	void OnPlace()
	{
		var select = TraceSelect();
		IsValidState = select.IsValid();
		if ( !IsValidState ) return;

		Spawn( select, GetPlacementTransform( select ), Text, TextColor, Size );
		ShootEffects( select );
	}

	public override void OnControl()
	{
		base.OnControl();

		var select = TraceSelect();
		IsValidState = select.IsValid();
		if ( !IsValidState ) return;

		var transform = GetPlacementTransform( select );
		var textSize = TextScreen.EstimateWorldTextSize( Text, Size );
		var screenWidth = textSize.x;
		var screenHeight = textSize.y;
		DebugOverlay.Box( new BBox( new Vector3( -1.0f, -screenWidth * 0.5f, -screenHeight * 0.5f ), new Vector3( 1.0f, screenWidth * 0.5f, screenHeight * 0.5f ) ), TextColor.WithAlpha( 0.35f ), 0.0f, transform );
	}

	Transform GetPlacementTransform( SelectionPoint select )
	{
		var hit = select.WorldTransform();
		var rotation = Rotation.LookAt( -hit.Rotation.Forward, Vector3.Up );
		return new Transform( hit.Position + hit.Rotation.Forward * 1.0f, rotation );
	}

	[Rpc.Host]
	public void Spawn( SelectionPoint point, Transform tx, string text, Color color, float size )
	{
		if ( !CanUseToolOn( point ) )
			return;

		if ( !TryUseToolSpawnLimit() )
			return;

		if ( !TryUseToolActionCooldown() )
			return;

		var go = new GameObject( false, "textscreen" );
		go.Tags.Add( "removable" );
		go.WorldTransform = tx;

		var textScreen = go.AddComponent<TextScreen>();
		textScreen.Apply( text, color, size, TextScreen.DefaultWidth, TextScreen.DefaultHeight );

		RegisterToolSpawnedObject( go );
		go.NetworkSpawn( true, null );

		Track( go );

		var undo = Player.Undo.Create();
		undo.Name = "Text Screen";
		undo.Icon = "text_fields";
		undo.Add( go );
	}
}
