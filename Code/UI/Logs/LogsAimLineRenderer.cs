namespace Sandbox;

public sealed class LogsAimLineRenderer : Renderer
{
	public Vector3 Start { get; set; }
	public Vector3 End { get; set; }
	public Color Color { get; set; } = Color.White;
	public float Width { get; set; } = 6f;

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
		if ( !_line.IsValid() )
			return;

		_line.Transform = global::Transform.Zero;
		_line.RenderingEnabled = true;
		_line.Flags.CastShadows = false;
		_line.Opaque = true;
		_line.Material = _material;
		_line.Attributes.SetCombo( "D_BLEND", 0 );

		_line.StartLine();
		_line.AddLinePoint( Start, Color, Width );
		_line.AddLinePoint( End, Color, Width );
		_line.EndLine();
	}
}
