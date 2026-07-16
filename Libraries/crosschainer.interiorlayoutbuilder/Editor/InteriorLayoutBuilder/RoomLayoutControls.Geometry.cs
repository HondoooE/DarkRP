using Editor;

namespace ReusableRoomLayout;

internal sealed partial class RoomLayoutControls
{
	private LineEdit windowFrameThicknessEdit;

	private void OnWindowFrameThicknessEdited()
	{
		if ( TryReadFloatEdit( windowFrameThicknessEdit, out var thickness ) )
		{
			GetTool()?.SetWindowFrameThickness( thickness );
		}
	}
}
