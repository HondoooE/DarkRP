using System.Collections.Generic;

namespace Sandbox;

public sealed class ChromeTabState
{
	public string AddressQuery { get; set; } = "";
	public string SearchQuery { get; set; } = "";
	public string LastQuery { get; set; } = "";
	public string PageTitle { get; set; } = "";
	public ChromeViewState PageState { get; set; } = ChromeViewState.Home;
	public List<ChromeHistoryEntry> History { get; } = [];
	public int HistoryIndex { get; set; } = -1;

	public static ChromeTabState CreateHome()
	{
		var tab = new ChromeTabState();
		tab.History.Add( new ChromeHistoryEntry( "", "", "", "", ChromeViewState.Home ) );
		tab.HistoryIndex = 0;
		return tab;
	}
}

public sealed record ChromeHistoryEntry(
	string AddressQuery,
	string SearchQuery,
	string LastQuery,
	string PageTitle,
	ChromeViewState PageState );

public enum ChromeViewState
{
	Home,
	KnownPage,
	NotFound
}
