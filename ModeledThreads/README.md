# Modeled Threads for Autodesk Inventor

Cuts real helical threads. Adds a **Modeled Threads** panel with two buttons to the 3D Model tab of a part.

## Use

**Model Threads**
1. Make tapped holes with Inventor's own Hole command, as usual.
2. Click **Model Threads**, then **Add all tapped holes and threads**, or pick individual holes.
3. Click OK. Size, class, hand and depth come from each hole.

Plain holes and shafts work too: pick the face and choose the thread in the dialog. Shafts can also get a lead-in chamfer and an undercut. One Undo removes the whole operation.

- **Length**: blank uses the depth set in the hole, or the full length.
- **Radial clearance**: extra gap for 3D-printed threads. 0 is nominal.

**Update Threads**: click after changing the size or depth of a threaded hole. Moving a hole usually needs no update.

## Good to know

- Sizes come from Inventor's own thread table, at the middle of the tolerance class. Flank angle is not in that table, so it is set by family: 60 deg, 55 deg for BSP/G pipe, 30 deg for trapezoidal, 29 deg for Acme.
- Tapped holes must be modelled at minor or tap drill diameter (Document Settings > Modeling > Tapped Hole Diameter; minor is the default).
- Taper threads such as NPT need a hole made as Taper Tapped.
- Modelled threads are heavy. Use them where you need them (printing, sections, renders) and suppress the coil features otherwise.
- After deleting a thread, its hidden axis, plane and start point may remain in the browser and can be deleted.
- If a hole starts on a curved or sloped face, the thread's start is fixed in space. Delete and re-add the thread if you move that hole.
- New holes added to a feature after threading need Model Threads run again. Existing threads are skipped.

## Install, update, remove

The compiled add-in is in `bin`, so there is nothing to build. Close Inventor, then in PowerShell from this folder:

    powershell -ExecutionPolicy Bypass -File .\install.ps1 -Version 2027
    powershell -ExecutionPolicy Bypass -File .\install.ps1 -Version 2027 -Uninstall

For Inventor 2026 use `-Version 2026`.

After changing the source, run `build.ps1` the same way before installing, and commit the new `bin` files with your change. The build uses the C# compiler included in Windows.
