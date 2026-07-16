using Sandbox.UI;
namespace Sandbox;

public partial class DupesFooter : Panel
{
	protected override int BuildHash() => HashCode.Combine( CanSaveDupe() );

	bool CanSaveDupe()
	{
		var mode = Player.FindLocalToolMode<Duplicator>();
		if ( mode is null ) return false;

		// toolgun isn't out, not in duplicator mode
		if ( !mode.Active ) return false;

		if ( string.IsNullOrWhiteSpace( mode.CopiedJson ) ) return false;

		return true;
	}

	void MakeSave()
	{
		var mode = Player.FindLocalToolMode<Duplicator>();
		if ( mode is null ) return;

		_ = new StringQueryPopup
		{
			Title = "#spawnmenu.dupes.save_title",
			Prompt = "#spawnmenu.dupes.save_prompt",
			Placeholder = "#spawnmenu.dupes.name_placeholder",
			ConfirmLabel = "#spawnmenu.common.save",
			InitialValue = $"Dupe {DateTime.Now:yyyy-MM-dd HH-mm}",
			OnConfirm = name => mode.Save( name ),
			Parent = FindPopupPanel()
		};
	}
}
