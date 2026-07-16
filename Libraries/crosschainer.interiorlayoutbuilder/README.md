# Interior Layout Builder

Interior Layout Builder is an editor-only s&box tool for blocking out room layouts. It lets you draw rooms, add doors and windows, connect rooms with corridors, assign materials, and rebuild the result as normal scene objects.

The tool is meant for fast map layout work. Generated geometry is disposable; the editable layout data is saved separately and can be rebuilt whenever needed.

## Demo

![Interior Layout Builder room layout screenshot](demo/house1.png)

![Interior Layout Builder generated interior screenshot](demo/house2.png)

![Interior Layout Builder window and wall material screenshot](demo/house3.png)

![Interior Layout Builder connected rooms screenshot](demo/house4.png)

Video demo: [`demo/demo.mp4`](demo/demo.mp4)

## Install

Install the published package from `View > Library Manager` in the s&box editor.

For a local development checkout, copy the whole `Libraries/InteriorLayoutBuilder` folder into another s&box project's `Libraries` folder.

s&box compiles code inside this library's `Editor` folder as editor code, so this tool is not included as runtime gameplay code.

## Open

1. Open a `.scene` in the s&box editor.
2. Open `View > Interior Layout Builder`.
3. Activate the scene tool with one of these options:
   - Press `Activate Interior Layout Builder` in the dock.
   - Use the scene viewport tool dropdown and choose `Scene > Interior Layout Builder`.

If the tool is missing, wait for the editor project to compile or reload the project after fixing compile errors.

## Basic Workflow

1. Choose `Create Room` and drag in the viewport to draw a room.
2. Choose `Create Door` and click a room wall to add a door.
3. Choose `Create Window` and click a room or corridor wall to add a window.
4. Choose `Create Corridor`, click a start door, click points for the corridor path, then click the target door.
5. Choose `Select` to move rooms, doors, and windows without creating new items.
6. Adjust dimensions and materials in the dock.
7. Generated scene geometry appears under `Generated Interior Layout` as layout edits are committed.

Use `Rebuild` when you want to force regeneration, such as after changing generated objects by hand.

## Modes

| Mode | Use |
| --- | --- |
| `Select` | Select existing rooms, corridors, doors, and windows. Drag rooms, doors, or windows to move them. Use room and corridor resize handles. |
| `Create Room` | Drag a rectangle to create a room. Existing rooms can also be selected and moved. |
| `Create Door` | Click a room wall or corridor side wall to add a door. Drag an existing door to move it along its wall. |
| `Create Window` | Click a room wall or corridor side wall to add a window. Drag an existing window to move it along its wall. |
| `Create Corridor` | Click a start door, place corridor bend points, then click an end door. |

Use `Escape` to cancel the current draw or move operation.

## Selecting Items

Click layout lines or generated geometry while the tool is active. If something is hard to click, use `Select...` in the dock.

The `Selected` section shows controls for the current item:

- Doors: width, height, door-frame material.
- Windows: width, height, sill height, window-frame material.
- Rooms: floor, wall, cap, baseboard, threshold, and roof material overrides.
- Corridors: floor, wall, cap, baseboard, threshold, and roof material overrides.

Use `Delete` in the dock, or the keyboard `Delete` key, to remove the selected item.

Deleting a room also removes its doors, windows, and connected corridors. Deleting a corridor removes doors and windows owned by that corridor.

## Settings

Settings are saved with the layout.

| Tab | Controls |
| --- | --- |
| `Wall` | Wall height. |
| `Doors` | Default door width, default door height, and door frame thickness. |
| `Windows` | Default window width, height, sill height, and frame thickness. |
| `Baseboards` | Enable baseboards and set their height/depth. |
| `Thresholds` | Enable doorway threshold strips and set their depth. |
| `Roof` | Enable roofs and set roof thickness. |

Door and window defaults only apply to newly created openings. Existing doors and windows keep their own dimensions and are edited from the `Selected` section.

## Materials

Use `Default Materials` to choose the inherited materials for generated surfaces.

Available material slots include:

- floor
- outer wall
- inner wall
- wall cap
- baseboard
- door frame
- window frame
- corridor floor
- threshold
- roof

Each material row has a `Scale` field. Scale is the number of world units before the material repeats. Clear a selected item's material or scale field to inherit the default again.

Only `.vmat` material assets are intended for picking from the UI.

## Saving

Layouts are saved per scene under `room-layouts/by-scene/`.

Example:

```text
scenes/missions/block7.scene
room-layouts/by-scene/scenes/missions/block7.roomlayout.json
```

The tool auto-loads the current scene layout when activated and auto-saves after layout edits. Entering Play mode and returning to the editor should not lose the editable layout.

Older `room-layouts/default.roomlayout.json` data is copied into the current scene layout once if the scene already contains generated interior layout geometry and no scene-specific layout exists.

Use `Reset Layout` only when you want to delete the editable layout for the active scene.

## Generated Geometry

Committed layout edits create or update a `Generated Interior Layout` root in the scene while generated geometry is enabled. `Rebuild` forces the same generation pass manually.

Generated objects include:

- merged room and corridor floors
- merged wall bodies and wall caps
- optional roofs
- door and window frames
- corridor thresholds
- colliders for floors, walls, roofs, and frames

Baseboards are visual trim only and do not add collision.

Generated geometry can be cleared or rebuilt without deleting the editable layout data. If Play mode discards generated scene objects, press `Rebuild` again after returning to scene editing.

## Undo

While the tool is active:

- `Ctrl+Z` undoes layout edits.
- `Ctrl+Y` redoes layout edits.

Undo and redo apply to layout operations such as creating, moving, resizing, deleting, and changing materials. Automatic generated-geometry rebuilds are not added as separate undo steps.

## Notes

Generated visuals use `MeshComponent` and `PolygonMesh` meshes instead of scaled cube props. UVs are projected in world units so tiled materials do not stretch across large surfaces.

Floors, roofs, walls, and caps are merged into larger meshes where possible. Separate generated `BoxCollider` objects provide collision.

Corridor width is clear walkable width. Corridor side walls are generated outside that clear width, and connected room door openings are cut to the corridor's effective clear width.

Doors and windows placed on corridor side walls are owned by that corridor.

## License

See `LICENSE.md`.
