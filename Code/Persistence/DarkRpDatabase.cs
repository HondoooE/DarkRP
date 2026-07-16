public static class DarkRpDatabase
{
	static bool _warnedUnavailable;

	public sealed record Statement( string Sql, IReadOnlyDictionary<string, object> Parameters = null );

	[ConVar( "drp.mysql_enabled", ConVarFlags.Server, Help = "Reserved for external DarkRP persistence. Direct MySQL drivers are blocked by the S&box whitelist." )]
	public static bool Enabled { get; set; } = false;

	[ConVar( "drp.mysql_host", ConVarFlags.Server, Help = "Reserved MySQL host setting." )]
	public static string Host { get; set; } = "127.0.0.1";

	[ConVar( "drp.mysql_port", ConVarFlags.Server, Help = "Reserved MySQL port setting." )]
	public static int Port { get; set; } = 3306;

	[ConVar( "drp.mysql_database", ConVarFlags.Server, Help = "Reserved MySQL database setting." )]
	public static string Database { get; set; } = "vanto";

	[ConVar( "drp.mysql_user", ConVarFlags.Server, Help = "Reserved MySQL user setting." )]
	public static string User { get; set; } = "root";

	[ConVar( "drp.mysql_password", ConVarFlags.Server, Help = "Reserved MySQL password setting." )]
	public static string Password { get; set; } = "";

	public static bool IsAvailable
	{
		get
		{
			if ( Enabled && !_warnedUnavailable )
			{
				_warnedUnavailable = true;
				Log.Warning( "[DarkRP SQL] Direct MySQL access is blocked by the S&box whitelist. Using local persistence fallback." );
			}

			return false;
		}
	}

	public static List<Dictionary<string, object>> Query( string sql, IReadOnlyDictionary<string, object> parameters = null )
	{
		return new();
	}

	public static object Scalar( string sql, IReadOnlyDictionary<string, object> parameters = null )
	{
		return null;
	}

	public static int Execute( string sql, IReadOnlyDictionary<string, object> parameters = null )
	{
		return 0;
	}

	public static void ExecuteTransaction( IEnumerable<Statement> statements )
	{
	}

	public static object DbValue( string value )
	{
		return string.IsNullOrWhiteSpace( value ) ? null : value.Trim();
	}
}
