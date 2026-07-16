using Editor;

namespace ReusableRoomLayout;

public static class RoomLayoutMenu
{
	[Menu( "Editor", "Tools/Interior Layout Builder", "dashboard_customize" )]
	public static void OpenRoomLayoutTool()
	{
		EditorToolManager.SetTool( nameof( RoomLayoutTool ) );
	}
}
