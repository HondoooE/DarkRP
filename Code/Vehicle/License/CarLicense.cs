using System.Text.Json.Serialization;

namespace Sandbox;

/// <summary>
/// Immutable license plate data. Serializable for networking and persistence.
/// Two display lines: <see cref="Header"/> (small top text) and <see cref="Number"/> (main plate text).
/// </summary>
public record class CarLicense
{
	/// <summary>
	/// Main plate characters (e.g. "あ 12-34", "A 777 BC", "CUSTOM").
	/// </summary>
	[Property, JsonInclude, JsonPropertyName( "Number" )]
	public string Number { get; set; } = "";

	/// <summary>
	/// Small top-line text (e.g. region code "品川 500", "77 RUS", or empty for custom plates).
	/// </summary>
	[Property, JsonInclude, JsonPropertyName( "Header" )]
	public string Header { get; set; } = "";

	/// <summary>
	/// Format identifier used to pick correct visual style for rendering (font, color, layout).
	/// Maps to a <see cref="PlateFormat"/> entry.
	/// </summary>
	[Property, JsonInclude, JsonPropertyName( "FormatId" )]
	public string FormatId { get; set; } = "jp";

	// Legacy deserialization support — old saves used these property names
	[JsonInclude, JsonPropertyName( "PlateNumber" )]
	private string LegacyPlateNumber { set => Number = string.IsNullOrEmpty( Number ) ? value : Number; }

	[JsonInclude, JsonPropertyName( "Region" )]
	private string LegacyRegion { set => Header = string.IsNullOrEmpty( Header ) ? value : Header; }

	[JsonInclude, JsonPropertyName( "Country" )]
	private string LegacyCountry { set { /* ignored — FormatId replaces this */ } }

	/// <summary>Whether this plate has valid displayable data.</summary>
	public bool IsValid => !string.IsNullOrWhiteSpace( Number );

	public bool IsCustom => string.IsNullOrEmpty( Header );

	public override string ToString() => string.IsNullOrEmpty( Header ) ? Number : $"{Header} {Number}";
}
