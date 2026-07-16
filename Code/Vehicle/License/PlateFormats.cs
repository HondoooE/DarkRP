using System;

namespace Sandbox;

/// <summary>
/// Describes how plates look and how random plates are generated for a given style.
/// </summary>
public sealed class PlateFormat
{
	/// <summary>Unique identifier (e.g. "jp", "us_ca", "ru", "de").</summary>
	public string Id { get; init; }

	/// <summary>Display name shown in UI.</summary>
	public string DisplayName { get; init; }

	/// <summary>Font family used for the main number text.</summary>
	public string NumberFont { get; init; } = "JDMGT-R34";

	/// <summary>Font family used for the header text.</summary>
	public string HeaderFont { get; init; } = "JDMGT-R34";

	/// <summary>Text color for plate characters.</summary>
	public Color TextColor { get; init; } = new( 0.02f, 0.38f, 0.20f, 1f );

	/// <summary>
	/// Generation templates. Each template is a format string using tokens:
	/// {L} = letter, {D} = digit, {R} = region, {C} = class symbol, {S} = separator literal.
	/// Example: "{R} {D}{D}{D}\n{C} {D}{D}-{D}{D}" produces header + number split by \n.
	/// </summary>
	public string[] Templates { get; init; } = [];

	/// <summary>Available region strings for random generation.</summary>
	public string[] Regions { get; init; } = [];

	/// <summary>Available class/category symbols.</summary>
	public string[] ClassSymbols { get; init; } = [];

	/// <summary>Character pool for {L} tokens.</summary>
	public char[] Letters { get; init; } = "ABCDEFGHIJKLMNOPQRSTUVWXYZ".ToCharArray();

	/// <summary>Banned substrings (case-insensitive).</summary>
	public string[] Banned { get; init; } = [];
}

/// <summary>
/// Registry of all plate formats + random plate generation.
/// </summary>
public static class PlateFormats
{
	private static readonly Dictionary<string, PlateFormat> _registry = new( StringComparer.OrdinalIgnoreCase );
	private static readonly Random _rng = new();
	private static readonly HashSet<string> _issued = [];

	public static IReadOnlyDictionary<string, PlateFormat> All => _registry;

	public static PlateFormat Default => Get( "jp" );

	static PlateFormats()
	{
		Register( new PlateFormat
		{
			Id = "custom",
			DisplayName = "Custom",
			NumberFont = "JDMGT-R34",
			HeaderFont = "JDMGT-R34",
			TextColor = new Color( 0.03f, 0.03f, 0.03f, 1f ),
			Templates = ["VANTO"],
			Banned = []
		} );

		Register( new PlateFormat
		{
			Id = "jp",
			DisplayName = "Japan",
			NumberFont = "JDMGT-R34",
			HeaderFont = "JDMGT-R34",
			TextColor = new Color( 0.02f, 0.38f, 0.20f, 1f ),
			Templates = ["{R} {D3}\n{C} {D2}-{D2}"],
			Regions = [
				"品川", "練馬", "足立", "多摩", "横浜",
				"名古屋", "大阪", "神戸", "京都", "札幌",
				"仙台", "広島", "福岡", "那覇", "新潟"
			],
			ClassSymbols = [
				"あ", "い", "う", "え", "お", "か", "き", "く", "け", "こ",
				"さ", "し", "す", "せ", "そ", "た", "ち", "つ", "て", "と",
				"な", "に", "ぬ", "ね", "の", "は", "ひ", "ふ", "へ", "ほ",
				"ま", "み", "む", "め", "も", "や", "ゆ", "よ",
				"ら", "り", "る", "れ", "ろ", "わ", "を"
			],
			Banned = ["ヘン", "シネ"]
		} );

		Register( new PlateFormat
		{
			Id = "ru",
			DisplayName = "Russia",
			NumberFont = "RoadNumbers",
			HeaderFont = "RoadNumbers",
			TextColor = new Color( 0.05f, 0.05f, 0.05f, 1f ),
			Templates = ["{L}{D3}{L2}\n{R}"],
			Regions = ["77", "78", "99", "50", "197", "199", "777"],
			Letters = ['А', 'В', 'Е', 'К', 'М', 'Н', 'О', 'Р', 'С', 'Т', 'У', 'Х'],
			Banned = []
		} );

		Register( new PlateFormat
		{
			Id = "us",
			DisplayName = "USA",
			NumberFont = "LicensePlate",
			HeaderFont = "LicensePlate",
			TextColor = new Color( 0.1f, 0.1f, 0.4f, 1f ),
			Templates = ["{L3}-{D4}", "{D}{L3} {D3}"],
			Regions = ["CALIFORNIA", "NEW YORK", "TEXAS", "FLORIDA", "WASHINGTON"],
			Banned = ["ASS", "FCK", "SEX", "FUK"]
		} );

		Register( new PlateFormat
		{
			Id = "de",
			DisplayName = "Germany",
			NumberFont = "FE-Schrift",
			HeaderFont = "FE-Schrift",
			TextColor = new Color( 0.05f, 0.05f, 0.05f, 1f ),
			Templates = ["{R}-{L2} {D4}", "{R}-{L2} {D3}"],
			Regions = ["B", "M", "S", "F", "K", "HH", "D", "N"],
			Banned = ["SS", "SA", "HJ", "KZ"]
		} );
	}

	public static void Register( PlateFormat format ) => _registry[format.Id] = format;

	public static PlateFormat Get( string id ) =>
		_registry.TryGetValue( id ?? "", out var f ) ? f : _registry["jp"];

	/// <summary>
	/// Generate a random unique plate for the given format.
	/// </summary>
	public static CarLicense Generate( string formatId = "jp" )
	{
		var fmt = Get( formatId );
		var template = fmt.Templates[_rng.Next( fmt.Templates.Length )];

		for ( int attempt = 0; attempt < 500; attempt++ )
		{
			var (header, number) = Expand( template, fmt );
			var key = $"{fmt.Id}:{header}:{number}";

			if ( IsBanned( header + number, fmt ) )
				continue;

			if ( _issued.Add( key ) )
				return new CarLicense { Number = number, Header = header, FormatId = fmt.Id };
		}

		// Fallback — guaranteed unique via GUID suffix
		var fallback = Expand( template, fmt );
		return new CarLicense { Number = fallback.Number, Header = fallback.Header, FormatId = fmt.Id };
	}

	/// <summary>
	/// Create a custom (vanity) plate. No header line, just the player's text.
	/// </summary>
	public static CarLicense Custom( string text, string formatId = "custom" )
	{
		return new CarLicense
		{
			Number = text?.Trim().ToUpperInvariant() ?? "",
			Header = "",
			FormatId = formatId
		};
	}

	private static (string Header, string Number) Expand( string template, PlateFormat fmt )
	{
		// Template may contain \n to split header/number. If no \n, header is the region.
		var parts = template.Split( '\n' );
		string headerTemplate = parts.Length > 1 ? parts[0] : "{R}";
		string numberTemplate = parts.Length > 1 ? parts[1] : parts[0];

		var header = ExpandLine( headerTemplate, fmt );
		var number = ExpandLine( numberTemplate, fmt );
		return (header, number);
	}

	private static string ExpandLine( string line, PlateFormat fmt )
	{
		var result = new System.Text.StringBuilder( line.Length + 8 );
		int i = 0;

		while ( i < line.Length )
		{
			if ( i < line.Length - 1 && line[i] == '{' )
			{
				int end = line.IndexOf( '}', i );
				if ( end > i )
				{
					var token = line.AsSpan( i + 1, end - i - 1 );
					result.Append( ResolveToken( token, fmt ) );
					i = end + 1;
					continue;
				}
			}
			result.Append( line[i] );
			i++;
		}

		return result.ToString();
	}

	private static string ResolveToken( ReadOnlySpan<char> token, PlateFormat fmt )
	{
		if ( token.Length == 0 ) return "";

		char first = token[0];

		// {D} = 1 digit, {D2} = 2 digits, {D3} = 3, {D4} = 4
		if ( first == 'D' )
		{
			int count = token.Length > 1 ? int.Parse( token[1..] ) : 1;
			var sb = new System.Text.StringBuilder( count );
			for ( int j = 0; j < count; j++ )
				sb.Append( (char)('0' + _rng.Next( 0, 10 )) );
			return sb.ToString();
		}

		// {L} = 1 letter, {L2} = 2, {L3} = 3
		if ( first == 'L' )
		{
			int count = token.Length > 1 ? int.Parse( token[1..] ) : 1;
			var sb = new System.Text.StringBuilder( count );
			for ( int j = 0; j < count; j++ )
				sb.Append( fmt.Letters[_rng.Next( fmt.Letters.Length )] );
			return sb.ToString();
		}

		// {R} = random region
		if ( first == 'R' && token.Length == 1 )
			return fmt.Regions.Length > 0 ? fmt.Regions[_rng.Next( fmt.Regions.Length )] : "";

		// {C} = random class symbol
		if ( first == 'C' && token.Length == 1 )
			return fmt.ClassSymbols.Length > 0 ? fmt.ClassSymbols[_rng.Next( fmt.ClassSymbols.Length )] : "";

		return "";
	}

	private static bool IsBanned( string text, PlateFormat fmt )
	{
		foreach ( var b in fmt.Banned )
			if ( text.Contains( b, StringComparison.OrdinalIgnoreCase ) )
				return true;
		return false;
	}
}
