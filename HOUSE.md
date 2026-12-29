# The house file

The dashboard shows one house, from one file: `house.glb`. GLB is the binary form of [glTF 2.0](https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html), an open format that Blender and most other 3D programs can write. What the dashboard needs to know besides the shapes is written as *custom properties*, which are called `extras` in the file.

Two ways to make one:

- **With a script.** `tools/house_glb.py` writes the file, and `tools/make_example.py` is a whole house made with it. Needs only Python.
- **In a 3D program.** In Blender: draw the house in metres, with y as north and z up. Give the objects the custom properties below (Object properties → Custom properties). Export as glTF Binary with *Include → Custom Properties* on and compression off. Written from the specification; the tests read a file with that structure, but nobody has tried it with Blender itself yet.

Put it in `.house-dashboard/house.glb` in your user folder, or name another file in `HOUSE`. If something is wrong with it, the page says what.

## Objects

Give each object one of these properties. It counts for everything under that object too, until something further down says otherwise.

| Property | Means | Also |
|---|---|---|
| `part` = a name | Shapes to draw. Several objects may have the same name | |
| `room` = what it is called | The floor of a room: a flat shape. Its outline is the room, and its height is the floor. It isn't drawn, so the floor you see must be in a part | `view`: where it is shown. `label` = `[x, y]`: where its name goes, if not in the middle |
| `door` = `hinged`, `window` or `lift` | A leaf that is drawn open or closed, as its sensor says. Draw it closed, with its origin at the hinge and its own x axis along the leaf | `view`. `turn`: degrees it opens, + is anticlockwise seen from above. `open`: true if it is open when no sensor says anything. A `lift`, such as a garage door, goes up under the ceiling |
| `solid` = a name of a light level | What stops lamplight, seen from above: flat shapes where the walls are, with holes for doors and windows. Not drawn. A closed door stops light by itself, unless it has glass | |

The **name of the object** is the id of a room or a door. `layout.json` uses these ids to say which zone of the smart home is which room, and which door a sensor belongs to. `server/pretend/layout.json` is an example with explanations.

Only triangles, and one plain colour for each material: textures are left out. A material that is see-through (alpha blend, below 0.99) is glass.

## Looking into the rooms

The dashboard draws the parts as they are; it only cuts doors and windows. So a floor one looks down into needs walls that end about 1.3 m up. The example has the walls twice: cut off in the part `ground`, and whole in `shell`, which is only shown from outside.

## Views

A view is a button at the bottom of the page. The view called `out` is the whole place; a room there is outdoors.

Without a description, every name used as a `view` becomes one. It shows the part with the same name, and `out` shows everything that isn't below ground. To say more, put these on the scene (in Blender: Scene properties → Custom properties, with lists written as text, in JSON):

| Property | Means |
|---|---|
| `views` | A list, in the order of the buttons. See below |
| `levels` | The floor height of each light level: `{"ground": 0, "up": 2.65}`. Lamps on one level don't light another. Rooms with walls between them can share one, such as a house and its garage |
| `start` | The view to begin with |
| `icon` | The outline on the buttons: an SVG path in a box of 44 × 34 |
| `sun` | `{"lat": 60, "lon": 10}`, to know day from night. Whole degrees are enough |
| `made` | A remark of your own, such as which model the file was made from |

Each view:

| | |
|---|---|
| `id` | The name that rooms and doors use |
| `name`, `title`, `icon` | On the button, above the list, and what is filled in on the outline |
| `light` | Its light level. Left out: the same as `id` |
| `parts` | What is drawn: names, or `{"part": "ground", "light": "ground", "shade": 0.34}`, where a low `shade` makes it dim, such as the floor below |
| `box` | `[[x, y, z], [x, y, z]]`: what must fit on the screen |
| `turn`, `tilt`, `far` | From where: degrees from east (−90 is from the south), degrees above the ground, and how far away it fades |
| `cut` | Doors and windows are cut off at this height |
| `doors` | The views whose doors are drawn here. Left out: its own |
| `tap` | A box to tap in the view `out` to get here |

Heights are metres above the same zero as everything else in the file.
