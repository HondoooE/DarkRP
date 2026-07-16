[Icon( "text_fields" )]
[Title( "Text Screen" )]
public sealed class TextScreen : Component
{
	public const int MaxTextLength = 256;
	public const float MinTextSize = 12.0f;
	public const float MaxTextSize = 320.0f;
	public const float MinScale = 0.04f;
	public const float MaxScale = 4.0f;
	public const float MinWidth = 32.0f;
	public const float MaxWidth = 8192.0f;
	public const float MinHeight = 16.0f;
	public const float MaxHeight = 2048.0f;
	public const float DefaultWidth = 4096.0f;
	public const float DefaultHeight = 1024.0f;
	public const float DefaultRenderScale = 0.04f;
	public const float DefaultTextSize = 96.0f;
	const float MaxPanelRenderScale = 2.0f;
	const float PhysicsThickness = 2.0f;
	const float CharacterWidthFactor = 0.72f;
	const float LineHeightFactor = 1.15f;
	const float BoundsPadding = 24.0f;
	const float PanelPixelWorldScale = 0.04f;

	WorldPanel Panel;
	BoxCollider Collider;
	Rigidbody Body;

	[Property, Sync( SyncFlags.FromHost ), TextArea, Change( nameof( OnVisualChanged ) )]
	public string Text { get; set; } = "Text Screen";

	[Property, Sync( SyncFlags.FromHost ), Change( nameof( OnVisualChanged ) )]
	public string FontName { get; set; } = "Poppins";

	[Property, Sync( SyncFlags.FromHost ), Range( MinTextSize, MaxTextSize ), Change( nameof( OnVisualChanged ) )]
	public float TextSize { get; set; } = 48.0f;

	[Property, Sync( SyncFlags.FromHost ), Change( nameof( OnVisualChanged ) )]
	public Color TextColor { get; set; } = Color.White;

	[Property, Sync( SyncFlags.FromHost ), Range( MinScale, MaxScale ), Change( nameof( OnVisualChanged ) )]
	public float RenderScale { get; set; } = DefaultRenderScale;

	[Property, Sync( SyncFlags.FromHost ), Range( MinWidth, MaxWidth ), Change( nameof( OnVisualChanged ) )]
	public float Width { get; set; } = DefaultWidth;

	[Property, Sync( SyncFlags.FromHost ), Range( MinHeight, MaxHeight ), Change( nameof( OnVisualChanged ) )]
	public float Height { get; set; } = DefaultHeight;

	protected override void OnStart()
	{
		EnsureComponents();
		RefreshVisuals();
	}

	protected override void OnUpdate()
	{
		if ( !Panel.IsValid() || !Collider.IsValid() || !Body.IsValid() )
			EnsureComponents();
	}

	void OnVisualChanged()
	{
		RefreshVisuals();
	}

	void EnsureComponents()
	{
		Panel = GameObject.GetComponent<WorldPanel>();
		if ( !Panel.IsValid() )
			Panel = GameObject.AddComponent<WorldPanel>();

		if ( !GameObject.GetComponent<TextScreenPanel>( true ).IsValid() )
			GameObject.AddComponent<TextScreenPanel>();

		Collider = GameObject.GetComponent<BoxCollider>();
		if ( !Collider.IsValid() )
			Collider = GameObject.AddComponent<BoxCollider>();

		Body = GameObject.GetComponent<Rigidbody>();
		if ( !Body.IsValid() )
			Body = GameObject.AddComponent<Rigidbody>();

		GameObject.Tags.Add( "textscreen" );
	}

	void RefreshVisuals()
	{
		EnsureComponents();

		Text = SanitizeText( Text );
		TextSize = Math.Clamp( TextSize, MinTextSize, MaxTextSize );
		RenderScale = Math.Clamp( RenderScale, MinScale, MaxScale );
		Width = Math.Clamp( Width, MinWidth, MaxWidth );
		Height = Math.Clamp( Height, MinHeight, MaxHeight );

		var panelRenderScale = Math.Min( RenderScale, MaxPanelRenderScale );
		var transformScale = RenderScale / panelRenderScale;
		var textSize = EstimateTextSize( Text, TextSize );

		Panel.PanelSize = new Vector2( Width, Height );
		Panel.RenderScale = panelRenderScale;
		Panel.HorizontalAlign = WorldPanel.HAlignment.Center;
		Panel.VerticalAlign = WorldPanel.VAlignment.Center;
		Panel.LookAtCamera = false;
		Panel.InteractionRange = 0.0f;

		Collider.Center = Vector3.Zero;
		Collider.Scale = new Vector3( PhysicsThickness, textSize.x * panelRenderScale * PanelPixelWorldScale, textSize.y * panelRenderScale * PanelPixelWorldScale );
		Collider.IsTrigger = true;

		Body.Gravity = false;
		Body.MassOverride = 5.0f;
		Body.LinearDamping = 8.0f;
		Body.AngularDamping = 8.0f;

		GameObject.WorldScale = new Vector3( transformScale );
	}

	public void Apply( string text, Color color, float worldScale, float width, float height )
	{
		Text = SanitizeText( text );
		FontName = "Poppins";
		TextColor = color;
		RenderScale = Math.Clamp( worldScale, MinScale, MaxScale );
		TextSize = DefaultTextSize;
		Width = Math.Clamp( width, MinWidth, MaxWidth );
		Height = Math.Clamp( height, MinHeight, MaxHeight );

		RefreshVisuals();
	}

	public static Vector2 EstimateTextSize( string text, float textSize = DefaultTextSize )
	{
		text = SanitizeText( text );
		var lines = text.Split( '\n' );
		var longestLine = lines.Length > 0 ? lines.Max( x => x.Length ) : 1;
		var lineCount = Math.Max( lines.Length, 1 );

		var width = longestLine * textSize * CharacterWidthFactor + BoundsPadding * 2.0f;
		var height = lineCount * textSize * LineHeightFactor + BoundsPadding * 2.0f;

		return new Vector2( Math.Max( width, textSize ), Math.Max( height, textSize ) );
	}

	public static Vector2 EstimateWorldTextSize( string text, float scale, float textSize = DefaultTextSize )
	{
		var size = EstimateTextSize( text, textSize );
		return size * Math.Clamp( scale, MinScale, MaxScale ) * PanelPixelWorldScale;
	}

	public static string SanitizeText( string text )
	{
		if ( string.IsNullOrWhiteSpace( text ) )
			return "Text Screen";

		text = text.Replace( "\r\n", "\n" ).Replace( '\r', '\n' ).Trim();
		return text.Length <= MaxTextLength ? text : text[..MaxTextLength];
	}

}
