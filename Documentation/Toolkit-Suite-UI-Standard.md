# Toolkit suite UI standard

**Standardize usability. Preserve individuality.**

This guide lives in Project Aeternum. It describes a common interaction model for future toolkit work. Each game retains its own features, input bindings, art and release decisions.

## Visual identity

| Toolkit | Centerpiece | Visual direction |
| --- | --- | --- |
| Imperium — The Fatebinder’s Toolkit | Imperial Edict seal | Formal symmetry and the authority of Kyros’s Dominion |
| Aeternum — The Watcher’s Toolkit | Caed Nua | Midnight blue, ivory lettering, antique gold and luminous Adra |
| Meridian — The Captain’s Toolkit | The Defiant | Maritime instruments and the exploration of the Deadfire Archipelago |
| Tsunami — The Last Castoff’s Toolkit | Five-Tides astrolabe | Ancient mechanisms and the otherworldly science of the Ninth World |

Use the approved concept for each game. Reserve illustrated space for an overview. Give editors and long lists the full working area when needed. Use original or licensed artwork, or reference native assets from the player's installation where permitted.

## Recommended conventions

### Window and navigation

- Keep the title and emblem at the left. Group **Window settings**, **Minimize**, **Maximize** or **Restore**, and **Close** at the right, clear of the drag region.
- Minimize keeps the current place. Restore recalls the previous window bounds. Maximize fits the available game view without changing its resolution. Close returns control to the host screen. None of these actions should apply a pending edit.
- Put categories in a vertical sidebar. Keep the active category visible as content scrolls. Maintain stable category IDs when labels, language, filters or pinned positions change.
- Distinguish a selected category from the currently focused control. Use a persistent mark for selection and a visible outline for focus. Scroll focused rows into view.

### Controls and help

| Control | Expected behavior |
| --- | --- |
| Flat button | One activation performs one labeled action. Give hover, press, focus and unavailable states distinct appearances. |
| Toggle or checkbox | Show the current state with a mark or label as well as color. Preserve the existing setting and default. |
| Slider | Show the value and units. Use the same range and increments for pointer and directional input. |
| Dropdown | Display the current choice. Confirm a new selection explicitly. Back closes the list without changing the value. |
| Review prompt | Identify the target, current value, proposed change and any persistent save effects. Keep cancellation available. |

Keep help in a consistent location. Pointer hover and keyboard or controller focus should explain the same control, including prerequisites and when the change takes effect. Keep the explanation available when a feature is unavailable.

### Layout and input

- Use a distinct heading style, readable body type, aligned values and consistent spacing. Group related controls more closely than separate sections.
- Interface scale changes control geometry and spacing. Text scale changes lettering independently. Measure translated labels after scaling, wrap text and let rows grow. Stack columns or reduce artwork before sacrificing access to controls.
- Preserve the game's supported input methods. Back dismisses the innermost selection or review first. Avoid passing toolkit input through to gameplay. Keep focus on a safe navigation target after switching pages.
- When old and new controls coexist, route both through the same setting and validation logic. Preserve XML keys, profile values, shortcuts and confirmation rules. Keep resetting window layout separate from resetting gameplay preferences.

## Recommended verification

Check a compact window, a typical widescreen display and a wide display. Include minimum and maximum text and interface settings independently and together. Try long translations and alternate scripts. Check wrapping, scrolling, edge clamping, focus visibility, input switching and restoration after resizing. Open an existing profile, cancel an edit, then save and reload one intentional change. Compare the other settings with their prior values.

## Aeternum 5.1.0

The [configuration window](../FEATURES.md#configuration-window) retains all nineteen categories. **Stronghold** opens a Caed Nua overview with routes to the eight existing management pages. **Window settings** separates layout controls from the active profile’s interface and text scales.

See [verification and limits](Verification.md) for the tested inputs, configurations and languages. The design guidance for the other three toolkits describes an intended experience. Each project requires separate implementation and verification.
