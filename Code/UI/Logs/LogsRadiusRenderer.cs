namespace Sandbox;

public sealed class LogsRadiusRenderer : Renderer
{
	public Vector3 Center { get; set; }
	public float Radius { get; set; } = 256f;
	public Color Color { get; set; } = Color.Yellow;
	public float Width { get; set; } = 5f;

	SceneLineObject _line;
	Material _material;

	protected override void OnEnabled()
	{
		_line = new SceneLineObject( Scene.SceneWorld );
		_material = Material.Load( "materials/default/default_line.vmat" ).CreateCopy();
		_material.Set( "Color", Texture.White );
	}

	protected override void OnDisabled()
	{
		_line?.Delete();
		_line = null;
	}

	protected override void OnPreRender()
	{
		if ( !_line.IsValid() || Radius <= 0f )
			return;

		const int Segments = 96;

		_line.Transform = global::Transform.Zero;
		_line.RenderingEnabled = true;
		_line.Flags.CastShadows = false;
		_line.Opaque = true;
		_line.Material = _material;
		_line.Attributes.SetCombo( "D_BLEND", 0 );

		_line.StartLine();

		for ( var i = 0; i <= Segments; i++ )
		{
			var angle = MathF.PI * 2f * i / Segments;
			var point = Center + new Vector3( MathF.Cos( angle ) * Radius, MathF.Sin( angle ) * Radius, 3f );
			_line.AddLinePoint( point, Color, Width );
		}

		_line.EndLine();
	}
}
