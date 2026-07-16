using System.Text.Json;
using System.Text.RegularExpressions;
using Sandbox.UI;

public sealed class CityLawManager : Component
{
	public const int MaxLaws = 12;
	public const int MaxLawLength = 96;
	const string EmptyLawsJson = "[]";
	const int LawUpdateNoticeDelayMilliseconds = 90000;

	public static readonly IReadOnlyList<string> PermanentLaws =
	[
		"Du må ikke angribe eller stjæle fra borgere.",
		"Du må ikke eje eller sælge ulovlige våben.",
		"Du må ikke røve eller gå ind på privat ejendom uden tilladelse.",
		"Følg lovlige ordre fra politiet og borgmesteren."
	];

	static readonly Dictionary<string, string> LegacyLawTranslations = new( StringComparer.OrdinalIgnoreCase )
	{
		["Do not attack or steal from citizens."] = PermanentLaws[0],
		["Do not own or distribute illegal weapons."] = PermanentLaws[1],
		["Do not raid or enter private property without permission."] = PermanentLaws[2],
		["Follow lawful orders from Civil Protection and the Mayor."] = PermanentLaws[3],
		["Follow lawful orders from Civil Protection and the Mayor"] = PermanentLaws[3],
		["Follow lawful orders from Civil Protection and the mayor."] = PermanentLaws[3],
		["Follow lawful orders from Civil Protection and the mayor"] = PermanentLaws[3],
		["Follow lawful orders from Civil Protection and the Mayor's office."] = PermanentLaws[3],
		["Follow lawful orders from Civil Protection and the Mayor's office"] = PermanentLaws[3]
	};

	static readonly JsonSerializerOptions JsonOptions = new()
	{
		WriteIndented = false
	};

	[Property, Sync( SyncFlags.FromHost ), Change( nameof( OnLawsJsonChanged ) )]
	public string LawsJson { get; private set; } = EmptyLawsJson;

	[Property, Sync( SyncFlags.FromHost )]
	public int Revision { get; private set; }

	List<string> CachedLaws;
	bool LawUpdateNoticePending;

	public static CityLawManager Current => Game.ActiveScene?.Get<CityLawManager>();

	public IReadOnlyList<string> Laws => BuildPublicLaws( GetCachedLaws() );
	public int PermanentLawCount => PermanentLaws.Count;

	public static CityLawManager Ensure( Scene scene )
	{
		if ( scene is null )
			return null;

		var existing = scene.Get<CityLawManager>();
		if ( existing.IsValid() )
			return existing;

		var go = new GameObject( true, "City Law Manager" );
		var manager = go.AddComponent<CityLawManager>();
		go.NetworkSpawn( null );
		go.Network.SetOwnerTransfer( OwnerTransfer.Fixed );
		return manager;
	}

	[Rpc.Host]
	public void RequestAddLaw( string lawText )
	{
		var mayor = Player.FindForConnection( Rpc.Caller );
		if ( !CanManageLaws( mayor ) )
			return;

		var law = SanitizeLaw( lawText );
		if ( string.IsNullOrWhiteSpace( law ) )
		{
			Notices.SendNotice( Rpc.Caller, "block", Color.Red, "Enter a city law first.", 3 );
			return;
		}

		var laws = GetCachedLaws().ToList();
		if ( BuildPublicLaws( laws ).Count >= MaxLaws )
		{
			Notices.SendNotice( Rpc.Caller, "block", Color.Red, $"The city can only have {MaxLaws} laws.", 3 );
			return;
		}

		if ( BuildPublicLaws( laws ).Any( x => string.Equals( x, law, StringComparison.OrdinalIgnoreCase ) ) )
		{
			Notices.SendNotice( Rpc.Caller, "block", Color.Red, "That city law already exists.", 3 );
			return;
		}

		laws.Add( law );
		SetLaws( laws );
		ScheduleLawUpdateNotice();

		Notices.SendNotice( Rpc.Caller, "gavel", Color.Green, "City law added.", 3 );
	}

	[Rpc.Host]
	public void RequestRemoveLaw( int index )
	{
		var mayor = Player.FindForConnection( Rpc.Caller );
		if ( !CanManageLaws( mayor ) )
			return;

		var laws = GetCachedLaws().ToList();
		if ( index < 0 || index >= BuildPublicLaws( laws ).Count )
			return;

		if ( IsPermanentLawIndex( index ) )
		{
			Notices.SendNotice( Rpc.Caller, "block", Color.Red, "Permanent city laws cannot be removed.", 3 );
			return;
		}

		var customIndex = index - PermanentLaws.Count;
		if ( customIndex < 0 || customIndex >= laws.Count )
			return;

		laws.RemoveAt( customIndex );
		SetLaws( laws );
		ScheduleLawUpdateNotice();

		Notices.SendNotice( Rpc.Caller, "gavel", Color.Green, "City law removed.", 3 );
	}

	[Rpc.Host]
	public void RequestUpdateLaw( int index, string lawText )
	{
		var mayor = Player.FindForConnection( Rpc.Caller );
		if ( !CanManageLaws( mayor ) )
			return;

		var laws = GetCachedLaws().ToList();
		if ( index < 0 || index >= BuildPublicLaws( laws ).Count )
			return;

		if ( IsPermanentLawIndex( index ) )
		{
			Notices.SendNotice( Rpc.Caller, "block", Color.Red, "Permanent city laws cannot be changed.", 3 );
			return;
		}

		var customIndex = index - PermanentLaws.Count;
		if ( customIndex < 0 || customIndex >= laws.Count )
			return;

		var law = SanitizeLaw( lawText );
		if ( string.IsNullOrWhiteSpace( law ) )
		{
			Notices.SendNotice( Rpc.Caller, "block", Color.Red, "Enter a city law first.", 3 );
			return;
		}

		var duplicateLaw = BuildPublicLaws( laws )
			.Where( ( _, publicIndex ) => publicIndex != index )
			.Any( x => string.Equals( x, law, StringComparison.OrdinalIgnoreCase ) );
		if ( duplicateLaw )
		{
			Notices.SendNotice( Rpc.Caller, "block", Color.Red, "That city law already exists.", 3 );
			return;
		}

		laws[customIndex] = law;
		SetLaws( laws );
		ScheduleLawUpdateNotice();

		Notices.SendNotice( Rpc.Caller, "gavel", Color.Green, "City law changed.", 3 );
	}

	public void ClearLaws()
	{
		if ( !Networking.IsHost )
			return;

		SetLaws( [] );
	}

	void SetLaws( IReadOnlyList<string> laws )
	{
		if ( !Networking.IsHost )
			return;

		var cleanedLaws = laws
			.Select( SanitizeLaw )
			.Where( x => !string.IsNullOrWhiteSpace( x ) )
			.Where( x => !PermanentLaws.Any( permanent => string.Equals( permanent, x, StringComparison.OrdinalIgnoreCase ) ) )
			.Distinct( StringComparer.OrdinalIgnoreCase )
			.Take( Math.Max( 0, MaxLaws - PermanentLaws.Count ) )
			.ToList();

		CachedLaws = cleanedLaws;
		LawsJson = JsonSerializer.Serialize( cleanedLaws, JsonOptions );
		Revision++;
	}

	void OnLawsJsonChanged( string oldValue, string newValue )
	{
		CachedLaws = null;
	}

	async void ScheduleLawUpdateNotice()
	{
		if ( !Networking.IsHost || LawUpdateNoticePending )
			return;

		LawUpdateNoticePending = true;
		await Task.Delay( LawUpdateNoticeDelayMilliseconds );

		if ( !GameObject.IsValid() )
			return;

		LawUpdateNoticePending = false;
		Scene.Get<Chat>()?.AddSystemText( "[INFO] Byens love er blevet opdateret!" );
	}

	List<string> GetCachedLaws()
	{
		if ( CachedLaws is not null )
			return CachedLaws;

		CachedLaws = ParseLaws( LawsJson );
		return CachedLaws;
	}

	static List<string> ParseLaws( string lawsJson )
	{
		if ( string.IsNullOrWhiteSpace( lawsJson ) )
			return [];

		try
		{
			return (JsonSerializer.Deserialize<List<string>>( lawsJson ) ?? [])
				.Select( SanitizeLaw )
				.Where( x => !string.IsNullOrWhiteSpace( x ) )
				.Where( x => !PermanentLaws.Any( permanent => string.Equals( permanent, x, StringComparison.OrdinalIgnoreCase ) ) )
				.Distinct( StringComparer.OrdinalIgnoreCase )
				.Take( Math.Max( 0, MaxLaws - PermanentLaws.Count ) )
				.ToList();
		}
		catch ( JsonException )
		{
			return [];
		}
	}

	static string SanitizeLaw( string lawText )
	{
		var law = TranslateLegacyLaw( Regex.Replace( lawText ?? string.Empty, @"\s+", " " ).Trim() );

		if ( law.Length <= MaxLawLength )
			return law;

		return law[..MaxLawLength].Trim();
	}

	public static string TranslateLegacyLaw( string law )
	{
		if ( string.IsNullOrWhiteSpace( law ) )
			return law;

		var normalizedLaw = law.Trim();
		if ( LegacyLawTranslations.TryGetValue( normalizedLaw, out var translatedLaw ) )
			return translatedLaw;

		if ( normalizedLaw.StartsWith( "Follow lawful orders from Civil Protection", StringComparison.OrdinalIgnoreCase ) )
			return PermanentLaws[3];

		return normalizedLaw;
	}

	static bool CanManageLaws( Player player )
	{
		return player.IsValid() && player.IsMayor;
	}

	public static bool IsPermanentLawIndex( int index )
	{
		return index >= 0 && index < PermanentLaws.Count;
	}

	static IReadOnlyList<string> BuildPublicLaws( IReadOnlyList<string> customLaws )
	{
		return PermanentLaws
			.Concat( customLaws ?? [] )
			.Select( TranslateLegacyLaw )
			.Take( MaxLaws )
			.ToList();
	}
}
