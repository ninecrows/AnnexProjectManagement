# Annex Planner

A WPF tool for laying out cabinets (and later other items) in the in-law apartment, from the
measurements in `Walls.txt` and `Cabinets.json`.

## Build and run

Requires the .NET 10 SDK on Windows.

```
dotnet build AnnexPlanning.sln
dotnet test
dotnet run --project src/AnnexPlanning.App
```

On startup the app looks for `Walls.txt` in the folder given on the command line, else in the nearest
folder above the executable (so running from `bin\Debug` inside this folder finds the files here).
**Open folder…** picks another folder. The arrangement is saved to `Layout.json` next to the inputs.

## Installer

`installer/AnnexPlanning.Installer` builds `AnnexPlanning.msi` with the WiX Toolset v7. The MSI holds:

- the app, published self-contained for 64-bit Windows, so the target PC doesn't need .NET;
- a Start menu shortcut;
- the solution folder's current `Walls.txt`, `Cabinets.json` and `Layout.json` (if there is one), in
  `Program Files\Annex Planner\Reference`.

```
dotnet build installer\AnnexPlanning.Installer\AnnexPlanning.Installer.wixproj -c Release
dotnet build installer\AnnexPlanning.Installer\AnnexPlanning.Installer.wixproj -c Release -p:ProductVersion=1.1.0
```

The second form stamps a version number. The MSI ends up under `installer\AnnexPlanning.Installer\bin\`.

- **EULA:** WiX v7 asks you to accept its Open Source Maintenance Fee EULA once before it will build. See
  the comment at the top of the `.wixproj` (personal use under US$10,000 a year owes no fee).
- **Not part of normal builds:** the installer is in the solution, but solution builds and `dotnet test`
  skip it. Visual Studio needs the FireGiant HeatWave extension to open `.wixproj` files; the command line
  needs nothing extra.

On first run, an installed copy copies the reference files to **Documents\Annex Planner**, and edits and
saves go there. Reinstalling or upgrading never overwrites that copy. The app also remembers the last
folder you opened (in `%LocalAppData%\AnnexPlanning\settings.json`), and **Open folder…** switches to
another one.

## Projects

| Project | What it holds |
|---|---|
| `src/AnnexPlanning.Core` | No WPF. Parsers, wall layout solver, snapping, collision and clearance checks, persistence, and `SceneBuilder` (the plan as 3D boxes). |
| `src/AnnexPlanning.App` | WPF front end: `PlanCanvas` (top-down editor drawn with `OnRender`), MVVM view models. |
| `tests/AnnexPlanning.Core.Tests` | xUnit tests for Core. Some also run against the real files in this folder. |

Units are inches throughout. Plan coordinates have +X right and +Y up, with the datum at the origin.

## Using the editor

- **Add cabinets:** double-click one in the list, or click **Stage all unplaced below plan** to set
  every cabinet out in rows under the plan, ready to drag in.
- **Move:** drag a cabinet. It snaps to wall faces and to other cabinets' edges, both butting and
  aligning. Hold **Alt** to move freely. Use the arrow keys to nudge ½", or 6" with Shift.
- **Rotate:** R / Shift+R. The thick edge marks the front.
- **Other keys:** Delete removes, Ctrl+D duplicates, F zooms to fit.
- **Navigate:** wheel zooms; drag empty space, or right/middle-drag, to pan.
- **Uppers:** cabinets with `loc:"high"` hang with their top at the ceiling and are drawn as dashed
  translucent boxes over the bases. Toggle **Base items** / **Upper items** to work on one layer.
  **On floor** and **Top at ceiling** change an item's height; you can also type exact X/Y/height values.
- **Cabinet properties:** right-click a cabinet for **Properties…**, Rotate, Duplicate and Delete.
  Double-clicking a cabinet, Alt+Enter, or the **Properties…** button also open the Properties window. It
  edits two kinds of values:
  - **The cabinet:** description, width, depth, height, and base or upper. These are shared by every copy
    and written back to Cabinets.json when you save the layout. The first save keeps the original as
    `Cabinets.json.bak`, and the file is rewritten as standard JSON.
  - **This placement:** position, rotation and height above the floor.

  Copies hung at the default height follow a height change. Right-dragging still pans.
- **Door and window properties:** right-click or double-click a door or window on the plan. You can edit
  its width, height and distance from the wall's L/B end; the window also shows the distance from the
  other end. Doors add swing (into the room, or up/down/left/right) and hinge side; windows add sill
  height. The plan and eye view update straight away. On save, only that door's or window's line in
  Walls.txt is rewritten. Every other line and comment stays as it was, and the first save keeps
  `Walls.txt.bak`.
- **Red outline:** the cabinet overlaps another at the same height, or a wall face runs through it.
- **Messages:** lists everything the parsers and solver weren't sure about.
- **Eye-level view:** click **Place view**, then click where you're standing on the plan and drag toward
  where you're looking. A purple marker shows the spot, direction and field of view, and the
  **Eye view** window opens. It shows the room from head height (63" by default), with walls at their
  real thickness, doors and windows cut at their actual heights (the `^` sill height), and cabinets at
  their mounted heights. It updates live as you move things. Drag the marker to move it, or its arrow tip
  to turn it. In the eye view, ←/→ turn, ↑/↓ walk, Page Up/Down change eye height and Shift makes moves
  finer. The slider sets the field of view. The marker is saved in Layout.json.

## Walls.txt

Each `wall` line describes the **interior face** of a room:

```
WallThickness: 5"
Ceiling 7.435'
Datum "A"/L                                   which wall end sits at (0,0)

wall "A" horiz 8.94' to "F"/B "B"/B           horiz|vert is optional
wall "E" horiz 14' to "NC"/L "F"/T-30"        -30" = 30" in from F's top end
wall "CCA" vert 2' to "CCB"/L "BC"/L-??       -?? = touches BC somewhere along it
wall "BD" 11.5' down to "BC"/L "E"/L          optional up|down|left|right hint (see below)

door in "A" @ 0L 37" x 6.875'                 distance from an end, then width x height
window "B" @ 15"+37"+22"B 37.5"x53" ^ 28.5"   ^ = sill height
door in "E" 4.6'R 5.5'L 47.5" x 7'            two positions are cross-checked
window in "NA" ??L 5.175' x 4.9' ^ 12"        ?? = not measured yet: shown centred, dashed orange
door in "A" @ 0L 37" x 6.875' opens down hinge left
```

Doors can say which way they swing (`opens up|down|left|right`, or `open`/`swings`) and which end
they're hinged at (`hinge left|right|top|bottom|up|down`, or `L/R/T/B`). Horizontal walls take up/down and
left/right; vertical walls take left/right and top/bottom. If either is left out, the door opens into
the room it was measured from, hinged at its L or B end. Anything else after a door or window's size
is reported in Messages, so typos don't pass silently.

Ends: horizontal walls have **L/R**, vertical walls have **B/T** (bottom/top of the plan). Lengths
accept `'`, `"`, bare numbers (inches) and sums. `#` or `//` starts a comment.

### How walls get their positions

The file says which wall ends touch, not where walls are, so `WallLayoutSolver` works the layout out.
It places the datum wall first. Then it keeps placing whichever wall has the clearest best fit: the
position where the most `to` references line up, without passing through another wall. When two
positions fit equally well, it tries each one, solves the rest of the plan, and keeps the one where
more references line up overall. Any remaining tie goes to the more compact plan. References count as
joined within 18", because the measurements ignore wall thickness at the corners.

When it had to guess, the wall is drawn dashed orange with a `?` after its name, and Messages says so.
If a guess is wrong, add a direction hint. The hint gives the way the wall runs away from its **first**
`to` reference, e.g. `wall "BDT" horiz 14.85' left to "H"/T "NB"/B`.

### Closing up the joints

The first layout pass only decides roughly where each wall goes. A second pass then adjusts the
measurements as a whole, like a surveyor's least-squares adjustment:

- Every joint that came within wall thickness + 2" is made to meet exactly.
- A wall that runs through to the far side of another wall stops one wall thickness short of it. For
  example, the bath's BD stops 5" below the kitchen's E, and BC starts 5" past F where it continues A's
  line.
- Two faces of one wall, with rooms on opposite sides, end up one thickness apart.
- Each wall keeps its measured length as closely as it can. The small errors from hand-measuring are
  spread over the lengths rather than left as gaps.

Walls whose adjusted length differs from the measurement by more than ½" are listed in Messages and
labelled `measured → adjusted` on the plan. Looser joints aren't trusted for lining things up, and
Messages lists those too.

### Walls with thickness

Each room is measured face to face, so wherever two rooms meet, their faces fall on (or near) the same
line. Examples are the bath's `BC` and the closet's `CCD`, or the kitchen's `E` and the bedroom's `BDT`.
After solving, `WallMerger` turns the faces into physical walls:

- Parallel faces closer together than `WallThickness` that run alongside each other become **one wall**.
  If the faces are apart, the wall fills the gap between them. If they coincide, the first face listed
  keeps its measured position, and the thickness goes on the other room's side.
- Wall ends extend only as far as the far side of the wall they run into, so corners fill in without
  stubs poking into the next room.
- Doors and windows cut through the whole wall, whichever face they were measured on.
- Cabinets snap to the wall's actual faces, and the red-outline check uses the full wall band.

Messages lists which faces were merged. Joints that miss by a few inches, from hand-measuring, show up
there as gap Info messages. Joints that miss by more than 18" are Warnings.

## Cabinets.json

The file is read leniently: unquoted keys, the extra brace level and leading zeros are all fine.
Each entry needs `w`, `d` and `h` (inches; width across the front, depth front to back). It can also
have `type` (`"corner"` draws a diagonal) and `loc` (`"high"` = upper cabinet).

## Where to go next

- A wall elevation view (select a wall, see its openings and cabinet heights face-on).
- An orbit-style 3D overview. `SceneBuilder` already produces the geometry, and `EyeViewWindow` shows how
  to turn it into WPF meshes.
- Undo/redo (wrap item edits in commands in `MainViewModel`).
- Item types beyond cabinets (appliances, furniture), each with its own colour.
