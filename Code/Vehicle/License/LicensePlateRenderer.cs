using Sandbox.Resources;
using System.Threading;

namespace Sandbox.Driving;

/// <summary>
/// Renders a license plate on a vehicle using decal textures generated from text.
/// Attach to each plate location (front/rear). References two <see cref="Decal"/> components
/// for the number line and the header line.
/// </summary>
[Icon( "badge" )]
[Title( "License Plate" )]
public sealed class LicensePlateRenderer : Component
{
	private const string DefaultPlateText = "Vanto";

	[Property, Sync( SyncFlags.FromHost ), Change] public CarLicense License { get; set; }

	[Property] public Decal Numbers { get; set; }
	[Property] public Decal Region { get; set; }

	/// <summary>
	/// How far to shift the number decal (local Z) when the header is hidden, to center it vertically on the plate.
	/// </summary>
	[Property] public float CustomCenterOffset { get; set; } = 0f;

	private CancellationTokenSource _cts;
	private Vector3 _numbersBasePos;

	private void OnLicenseChanged( CarLicense oldVal, CarLicense newVal )
	{
		Refresh();
	}

	protected override void OnEnabled()
	{
		if ( Numbers.IsValid() )
			_numbersBasePos = Numbers.LocalPosition;

		if ( License is null || !License.IsValid )
			License = PlateFormats.Custom( DefaultPlateText );

		Refresh();
	}

	protected override void OnDisabled()
	{
		_cts?.Cancel();
		_cts = null;
	}

	/// <summary>
	/// Force re-render of plate decals from current <see cref="License"/>.
	/// </summary>
	public void Refresh()
	{
		if ( License is null || !License.IsValid )
			License = PlateFormats.Custom( DefaultPlateText );

		ResolvePlateDecals();

		_cts?.Cancel();
		_cts = new CancellationTokenSource();
		_ = RenderAsync( _cts.Token );
	}

	private void ResolvePlateDecals()
	{
		if ( !Numbers.IsValid() )
			Numbers = FindPlateDecal( ["nomer", "numbers"], new Vector2( 1f, 1f ) );

		if ( !Region.IsValid() )
			Region = FindPlateDecal( ["region"], new Vector2( 1f, 1f ) );

		if ( Numbers.IsValid() && _numbersBasePos == default )
			_numbersBasePos = Numbers.LocalPosition;

		EnsureDecalDefinition( Numbers, new Vector2( 3.8f, 0.9f ) );
		EnsureDecalDefinition( Region, new Vector2( 1.2f, 0.32f ) );
	}

	private Decal FindPlateDecal( string[] childNames, Vector2 size )
	{
		var child = GameObject.Children.FirstOrDefault( x => childNames.Any( name => string.Equals( x.Name, name, StringComparison.OrdinalIgnoreCase ) ) );
		if ( !child.IsValid() )
			return null;

		var decal = child.Components.Get<Decal>( FindMode.EverythingInSelf );
		if ( !decal.IsValid() )
			decal = child.Components.Create<Decal>();

		EnsureDecalDefinition( decal, size );
		return decal;
	}

	private static void EnsureDecalDefinition( Decal decal, Vector2 size )
	{
		if ( !decal.IsValid() )
			return;

		if ( decal.Decals is null || decal.Decals.Count == 0 )
		{
			decal.Decals = [new DecalDefinition
			{
				ColorTexture = Texture.White,
				Tint = Color.White,
				ColorMix = 1f,
				Width = size.x,
				Height = size.y
			}];
		}

		decal.ColorTint = Color.White;
		decal.ColorMix = 1f;
	}

	private async Task RenderAsync( CancellationToken ct )
	{
		if ( License is null ) return;

		var fmt = PlateFormats.Get( License.FormatId );
		var numberFont = fmt.NumberFont;
		var headerFont = fmt.HeaderFont;
		var textColor = fmt.TextColor;

		// Generate number texture
		if ( Numbers.IsValid() && !string.IsNullOrEmpty( License.Number ) )
		{
			// Center the number vertically when header is hidden (custom plate)
			bool isCustom = string.IsNullOrEmpty( License.Header );
			Numbers.LocalPosition = isCustom
				? _numbersBasePos + Numbers.LocalTransform.Up * CustomCenterOffset
				: _numbersBasePos;

			var tex = await GenerateTextTexture( License.Number, numberFont, textColor, 90, 408, ct );
			if ( ct.IsCancellationRequested ) return;
			TrySetDecalTexture( Numbers, tex, new Vector2( 3.8f, 0.9f ) );
		}

		// Generate header texture
		if ( Region.IsValid() )
		{
			if ( !string.IsNullOrEmpty( License.Header ) )
			{
				Region.Enabled = true;
				var tex = await GenerateTextTexture( License.Header, headerFont, textColor, 80, 608, ct );
				if ( ct.IsCancellationRequested ) return;
				TrySetDecalTexture( Region, tex, new Vector2( 1.2f, 0.32f ) );
			}
			else
			{
				// Custom plate — hide header decal entirely
				Region.Enabled = false;
			}
		}
	}

	private static void TrySetDecalTexture( Decal decal, Texture texture, Vector2 size )
	{
		if ( !decal.IsValid() || texture is null )
			return;

		EnsureDecalDefinition( decal, size );
		if ( decal.Decals is null || decal.Decals.Count == 0 )
			return;

		decal.Decals[0] ??= new DecalDefinition
		{
			Tint = Color.White,
			ColorMix = 1f,
			Width = size.x,
			Height = size.y
		};

		decal.Decals[0].ColorTexture = texture;
	}

	private static async Task<Texture> GenerateTextTexture( string text, string font, Color color, int fontSize, int size, CancellationToken ct )
	{
		var generator = new TextTextureGenerator
		{
			TextScope = new TextRendering.Scope
			{
				FontName = font,
				Text = text,
				TextColor = color,
				FontSize = fontSize,
				LetterSpacing = 0,
				LineHeight = 1,
			},
			Size = size
		};

		await GameTask.WorkerThread();
		ct.ThrowIfCancellationRequested();

		return await generator.CreateAsync( new() { ForDisk = false }, ct );
	}
}
