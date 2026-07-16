using System;
using System.Collections.Generic;
using System.Text.Json;
using Editor;
using Sandbox;

namespace ReusableRoomLayout;

[EditorTool]
[Title( "Interior Layout Builder" )]
[Icon( "dashboard_customize" )]
[Alias( "roomlayout" )]
[Group( "Scene" )]
public sealed partial class RoomLayoutTool : EditorTool
{
	private const string DefaultLayoutDirectory = "room-layouts";
	private const string LegacyLayoutFileName = "default.roomlayout.json";
	private const string LegacyLayoutPath = DefaultLayoutDirectory + "/" + LegacyLayoutFileName;
	private const string SceneLayoutDirectory = DefaultLayoutDirectory + "/by-scene";
	private const string LayoutFileExtension = ".roomlayout.json";
	private const int MaxLayoutHistory = 64;
	private const float SelectDragThreshold = 4.0f;
	private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

	private readonly RoomLayoutGeometryBuilder builder = new();
	private readonly List<string> undoHistory = new();
	private readonly List<string> redoHistory = new();
	private RoomLayoutDocument document = new();
	private RoomLayoutToolMode mode = RoomLayoutToolMode.Select;
	private int selectedRoomId;
	private int selectedDoorId;
	private int selectedWindowId;
	private Vector2 dragStart;
	private Vector2 dragCurrent;
	private RoomLayoutRect moveStartBounds;
	private float moveStartOffset;
	private bool selectMovePending;
	private RoomLayoutSelectionKind selectMovePendingKind;
	private bool drawingRoom;
	private bool movingRoom;
	private bool movingDoor;
	private bool movingWindow;
	private bool resizingRoom;
	private BBox roomResizeStartBox;
	private BBox roomResizeDeltaBox;
	private int selectedCorridorId;
	private bool resizingCorridor;
	private BBox corridorResizeStartBox;
	private BBox corridorResizeDeltaBox;
	private bool drawingCorridor;
	private readonly List<RoomLayoutPoint> corridorDraftBendPoints = new();
	private Vector2 corridorDraftCurrent;
	private bool? corridorDraftForcedHorizontal;
	private string activeLayoutEditSnapshot;
	private string pendingUndoRollbackSnapshot;
	private List<string> pendingRedoRollbackHistory;
	private bool pendingUndoWasPushed;
	private bool layoutLoadAttempted;
	private string loadedLayoutPath;
	private bool deleteWasDown;
	private bool undoWasDown;
	private bool redoWasDown;

	public static RoomLayoutTool ActiveTool { get; private set; }
	public static RoomLayoutTool LiveTool => ActiveTool is { IsLive: true } tool ? tool : null;
	public bool IsLive => Manager?.CurrentTool == this;
	public string Summary => $"{document.Rooms.Count} rooms, {document.Doors.Count} doors, {document.Windows.Count} windows, {document.Corridors.Count} corridors";
	public string ModeName => drawingCorridor
		? "Create Corridor (drawing)"
		: mode switch
		{
			RoomLayoutToolMode.Select => "Select",
			RoomLayoutToolMode.Rooms => "Create Room",
			RoomLayoutToolMode.Doors => "Create Door",
			RoomLayoutToolMode.Windows => "Create Window",
			RoomLayoutToolMode.Corridors => "Create Corridor",
			_ => mode.ToString()
		};

	public override void OnEnabled()
	{
		ActiveTool = this;
		AllowGameObjectSelection = true;
		layoutLoadAttempted = false;
		LoadLayoutQuiet();
	}

	public override void OnDisabled()
	{
		CancelLayoutInteraction( restoreActiveEdit: true );

		if ( ActiveTool == this )
		{
			ActiveTool = null;
		}
	}

	public override void OnUpdate()
	{
		EnsureCurrentSceneLayoutLoaded();
		HandleKeyboard();
		DrawLayout();
		DrawSelectedRoomBounds();
		DrawSelectedCorridorBounds();
		HandleMouse();
	}

	public void SetMode( RoomLayoutToolMode nextMode )
	{
		CancelLayoutInteraction( restoreActiveEdit: true );
		mode = nextMode;
	}

	public void ClearLayout()
	{
		CancelLayoutInteraction( restoreActiveEdit: true );
		PushLayoutUndo();
		document = new RoomLayoutDocument();
		selectedRoomId = 0;
		selectedDoorId = 0;
		selectedWindowId = 0;
		selectedCorridorId = 0;
		drawingCorridor = false;
		movingDoor = false;
		movingWindow = false;
		selectMovePending = false;
		corridorDraftBendPoints.Clear();
		corridorDraftForcedHorizontal = null;
		CommitLayoutChange( true );
	}

	public void RebuildGeneratedGeometry()
	{
		document.GeneratedGeometryEnabled = HasLayoutContent();
		if ( !PersistLayoutQuiet() )
		{
			return;
		}

		var existing = RoomLayoutGeometryBuilder.FindGeneratedRoots( Scene );
		RebuildGeneratedGeometry( existing, true, true );
	}

	public void ClearGeneratedGeometry()
	{
		document.GeneratedGeometryEnabled = false;
		if ( !PersistLayoutQuiet() )
		{
			return;
		}

		var existing = RoomLayoutGeometryBuilder.FindGeneratedRoots( Scene );
		using ( SceneEditorSession.Active.UndoScope( "Clear Generated Interior Layout" )
			.WithGameObjectDestructions( existing )
			.Push() )
		{
			foreach ( var root in existing )
			{
				root.Destroy();
			}
		}
	}

	public void RefreshGeneratedGeometry()
	{
		RebuildGeneratedGeometryIfPresent();
	}

	private void RebuildGeneratedGeometryIfPresent( bool allowEmptyGeneratedClear = false )
	{
		var existing = RoomLayoutGeometryBuilder.FindGeneratedRoots( Scene );
		if ( existing.Count == 0 && (!document.GeneratedGeometryEnabled || !HasLayoutContent()) )
		{
			return;
		}

		if ( !allowEmptyGeneratedClear && !HasLayoutContent() )
		{
			Log.Warning( "Interior Layout Builder refused to rebuild generated geometry from an empty layout document." );
			return;
		}

		RebuildGeneratedGeometry( existing, HasLayoutContent(), false );
	}

	private void RebuildGeneratedGeometry( IReadOnlyList<GameObject> existing, bool buildNewRoot, bool recordUndo )
	{
		if ( !recordUndo )
		{
			foreach ( var root in existing )
			{
				root.Destroy();
			}

			if ( buildNewRoot )
			{
				builder.Build( Scene, document );
			}

			return;
		}

		using ( SceneEditorSession.Active.UndoScope( "Rebuild Interior Layout" )
			.WithGameObjectDestructions( existing )
			.WithGameObjectCreations()
			.Push() )
		{
			foreach ( var root in existing )
			{
				root.Destroy();
			}

			if ( buildNewRoot )
			{
				builder.Build( Scene, document );
			}
		}
	}

	private bool HasLayoutContent()
	{
		return document.Rooms.Count > 0 ||
			document.Doors.Count > 0 ||
			document.Windows.Count > 0 ||
			document.Corridors.Count > 0;
	}

	private void PushLayoutUndo()
	{
		PushLayoutUndo( SerializeLayout() );
	}

	private void PushLayoutUndo( string snapshot )
	{
		pendingUndoRollbackSnapshot = snapshot;
		pendingRedoRollbackHistory = null;
		pendingUndoWasPushed = false;

		if ( undoHistory.Count > 0 && undoHistory[^1] == snapshot )
		{
			return;
		}

		pendingRedoRollbackHistory = new List<string>( redoHistory );
		undoHistory.Add( snapshot );
		pendingUndoWasPushed = true;
		if ( undoHistory.Count > MaxLayoutHistory )
		{
			undoHistory.RemoveAt( 0 );
		}

		redoHistory.Clear();
	}

	private void BeginLayoutEdit()
	{
		activeLayoutEditSnapshot ??= SerializeLayout();
	}

	private void CommitLayoutEdit()
	{
		if ( activeLayoutEditSnapshot is null )
		{
			return;
		}

		var current = SerializeLayout();
		if ( activeLayoutEditSnapshot != current )
		{
			PushLayoutUndo( activeLayoutEditSnapshot );
			if ( !CommitLayoutChange() )
			{
				return;
			}
		}

		activeLayoutEditSnapshot = null;
	}

	private void UndoLayout()
	{
		if ( CancelLayoutInteraction( restoreActiveEdit: true ) )
		{
			return;
		}

		if ( undoHistory.Count == 0 )
		{
			return;
		}

		var current = SerializeLayout();
		var previous = undoHistory[^1];
		RestoreLayout( previous );
		if ( !CommitLayoutChange( !HasLayoutContent() ) )
		{
			RestoreLayout( current );
			return;
		}

		undoHistory.RemoveAt( undoHistory.Count - 1 );
		redoHistory.Add( current );
	}

	private void RedoLayout()
	{
		if ( CancelLayoutInteraction( restoreActiveEdit: true ) )
		{
			return;
		}

		if ( redoHistory.Count == 0 )
		{
			return;
		}

		var current = SerializeLayout();
		var next = redoHistory[^1];
		RestoreLayout( next );
		if ( !CommitLayoutChange( !HasLayoutContent() ) )
		{
			RestoreLayout( current );
			return;
		}

		redoHistory.RemoveAt( redoHistory.Count - 1 );
		undoHistory.Add( current );
	}

	private bool CancelLayoutInteraction( bool restoreActiveEdit )
	{
		var hadInteraction = drawingRoom ||
			movingRoom ||
			movingDoor ||
			movingWindow ||
			selectMovePending ||
			resizingRoom ||
			resizingCorridor ||
			drawingCorridor ||
			activeLayoutEditSnapshot is not null;

		if ( !hadInteraction )
		{
			return false;
		}

		var snapshot = activeLayoutEditSnapshot;
		activeLayoutEditSnapshot = null;

		if ( restoreActiveEdit && snapshot is not null )
		{
			RestoreLayout( snapshot );
			return true;
		}

		drawingRoom = false;
		movingRoom = false;
		movingDoor = false;
		movingWindow = false;
		selectMovePending = false;
		resizingRoom = false;
		resizingCorridor = false;
		CancelCorridorDraft();
		return true;
	}

}

public enum RoomLayoutToolMode
{
	Select,
	Rooms,
	Doors,
	Windows,
	Corridors
}
