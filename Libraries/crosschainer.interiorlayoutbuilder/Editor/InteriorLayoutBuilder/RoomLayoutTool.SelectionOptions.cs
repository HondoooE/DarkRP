using System.Collections.Generic;
using System.Linq;

namespace ReusableRoomLayout;

public sealed partial class RoomLayoutTool
{
	public bool HasSelectableLayoutItems =>
		document.Rooms.Count > 0 ||
		document.Doors.Count > 0 ||
		document.Windows.Count > 0 ||
		document.Corridors.Count > 0;

	public IEnumerable<RoomLayoutSelectionOption> GetSelectionOptions()
	{
		foreach ( var room in document.Rooms.OrderBy( room => room.Id ) )
		{
			var name = string.IsNullOrWhiteSpace( room.Name ) ? $"Room {room.Id}" : room.Name;
			yield return new RoomLayoutSelectionOption( RoomLayoutSelectionKind.Room, room.Id, name, "crop_square" );
		}

		foreach ( var door in document.Doors.OrderBy( door => door.Id ) )
		{
			yield return new RoomLayoutSelectionOption( RoomLayoutSelectionKind.Door, door.Id, $"Door {door.Id}", "door_front" );
		}

		foreach ( var window in document.Windows.OrderBy( window => window.Id ) )
		{
			yield return new RoomLayoutSelectionOption( RoomLayoutSelectionKind.Window, window.Id, $"Window {window.Id}", "window" );
		}

		foreach ( var corridor in document.Corridors.OrderBy( corridor => corridor.Id ) )
		{
			yield return new RoomLayoutSelectionOption( RoomLayoutSelectionKind.Corridor, corridor.Id, $"Corridor {corridor.Id}", "timeline" );
		}
	}

	public void SelectLayout( RoomLayoutSelectionKind kind, int id )
	{
		selectedRoomId = 0;
		selectedDoorId = 0;
		selectedWindowId = 0;
		selectedCorridorId = 0;

		switch ( kind )
		{
			case RoomLayoutSelectionKind.Room when document.FindRoom( id ) is not null:
				selectedRoomId = id;
				break;
			case RoomLayoutSelectionKind.Door when document.FindDoor( id ) is { } door:
				selectedRoomId = door.RoomId;
				selectedDoorId = id;
				break;
			case RoomLayoutSelectionKind.Window when document.FindWindow( id ) is { } window:
				selectedRoomId = window.RoomId;
				selectedWindowId = id;
				break;
			case RoomLayoutSelectionKind.Corridor when document.Corridors.Any( corridor => corridor.Id == id ):
				selectedCorridorId = id;
				break;
		}
	}
}

public enum RoomLayoutSelectionKind
{
	Room,
	Door,
	Window,
	Corridor
}

public readonly record struct RoomLayoutSelectionOption(
	RoomLayoutSelectionKind Kind,
	int Id,
	string Name,
	string Icon );
