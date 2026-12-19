---
title: Performance Tracking
sidebar_position: 4
---

# Performance Tracking

Where to look when a game runs slowly or a frame takes too long. The editor has two live profilers in the menu bar, the engine records how long scenes take to load, and frame-drop detection is something a game adds for itself.

| Tool | Where | Answers |
|---|---|---|
| **Performance Profiler** | Profiler > Performance Profiler | How long is a frame, how much memory is in use, how much is being drawn? |
| **Audio Profiler** | Profiler > Audio Profiler | Is the sound mixer keeping up? |
| **Loading diagnostics** | `voltage loading` | Which part of a scene load was slow? |
| **Frame-drop detection** | Your game's own code | Which frames were slow while playing, and what was happening? |

## Performance Profiler

**Profiler > Performance Profiler** opens a live window. The menu item is a tick: the window stays open across sessions until you untick it.

| Reading | Meaning |
|---|---|
| **FPS** and **ms** | Frames per second and the length of the last frame. Green is 55 FPS or more, amber is 30 or more, red is below 30. |
| **Frame time graph** | The last 120 frames, from 0 to 50 ms. A single tall spike is one slow frame; a raised floor is a scene that is slow all the time. |
| **Managed heap** | Memory the .NET garbage collector manages. Textures, audio buffers and other native memory are not included, so it reads lower than the process size in the system's task manager. Steady growth while nothing new is loaded points to a leak. |
| **GC collections** | How many collections each generation has had since the editor started. These only go up. Gen0 climbs fastest. Gen2 collections are the expensive ones: if that number climbs often during play, something is allocating in a hot path. |
| **Draw calls** | Draw calls in the last frame. A sudden rise usually means sprites stopped batching, for example because they no longer share a texture or material. |
| **Entities**, **Renderers**, **Renderables** | Counts for the active scene. |

Frame time comes from the engine's unscaled delta (`Time.UnscaledDeltaTime`), so pausing the game or changing its time scale does not distort it.

The numbers are for the editor's process. The editor draws its own windows on top of the game, so a frame in the editor is somewhat longer than the same frame in a built game. Compare like with like: measure before and after a change in the same place.

### Hitch detection

A hitch is one frame that takes much longer than the frames around it, seen as a short freeze or stutter. Two switches at the bottom of the window turn the game's own [frame-drop detector](#frame-drop-detection) on or off. Both are on by default and are saved in `ProjectSettings.json`, so they apply to everyone on the project.

| Switch | Applies to |
|---|---|
| **In the Editor** | Play sessions in the editor. Takes effect at once. |
| **In Debug builds** | Debug builds of the game. Takes effect in the next build. |

The switches do nothing in a game that has no detector.

## Audio Profiler

**Profiler > Audio Profiler** shows the software mixer's own counters.

| Reading | Meaning |
|---|---|
| **Backend** | Which audio backend is active and whether it is producing sound. |
| **Load** | Mixing time as a share of the time available for each block of sound. Sustained load above about 50% risks glitches. |
| **mix … ms / … ms (peak …)** | Average mixing time, the budget, and the worst case. |
| **Active voices** | Sounds playing now. |
| **Underruns** | Times the mixer could not deliver sound in time. Anything above zero was audible. |

The counters exist only on the software mixing backend. On another backend the window says so.

## Loading diagnostics

The engine times each stage of a scene load. Read the result through the [Editor Gateway](../gateway/README.md):

```
voltage loading            # the current load and the most recent one
voltage loading --history  # the last eight loads, their ordered events and slow operations
```

Timings are recorded in Debug builds, and in any build started with the environment variable `VOLTAGE_LOADING_TRACE=1`.

## An on-screen frame counter

`FramesPerSecondCounter` is a text component that averages the frame rate over a number of samples and docks to a corner of the screen. Add it to an entity when you want the number visible in the game itself, including in a build.

## Frame-drop detection

The profilers show what is happening now. They do not keep a record, so a stutter that happens once in ten minutes of play is gone before you can read it. **The engine has no built-in frame-drop detector**, only the switches above. A game that needs a detector adds it, and it is a small amount of code: time every frame, and when one runs long, write down what the game was doing.

A detector usually does five things.

1. Checks `ProjectSettings.Instance.HitchDetection.Enabled`, which returns the switch for the current run: the editor's or the Debug build's.
2. Measures each frame with `Time.UnscaledDeltaTime`, or with its own `Stopwatch` when it wants to time parts of the frame separately.
3. Compares the frame against a threshold in milliseconds. Twice the target frame time is a common starting point.
4. Ignores the frames it should expect to be slow, such as the first frames after a scene load.
5. Writes a line to the Debug Log with `Debug.Warn`, and saves the details in the player's config folder, which `Environment.SpecialFolder.ApplicationData` gives on every system.

### Example: Jolt

Jolt, a game built on Voltage, has a detector of this kind called `HitchTracker`. It follows the two switches in the Performance Profiler; its threshold in milliseconds is in the game's player data. It keeps the last 120 frame times, and reports a frame that is over the threshold and at least twice the recent average. Then it writes one line to the Debug Log:

```
Hitch 41.7 ms in Act1_Rooftop: report C:\Users\you\AppData\Roaming\Jolt\Hitches\20261122-141502-118_Act1_Rooftop.txt
```

and saves a short plain-text report and a screenshot in the `Jolt/Hitches` folder under `%AppData%` on Windows, `~/.config` on Linux and the Steam Deck, and `~/Library/Application Support` on macOS. The Debug Log line tells you it happened while you are in the editor; the report and the screenshot are there for afterwards.

### Tools that react to a frame drop

A detector that writes a Debug Log line can be read by other tools. The Vlogger capture plugin is one: give it the line with a star for the parts that change, such as `Hitch * ms in *`, and it backs off its own work when a drop is reported and logs what it was doing in the frames around it. A game can also call `Vlogger.ReportFrameDrop(milliseconds)` directly.

Plugins and editor tools can listen to every Debug Log entry through `Debug.OnLogEntry`.

## A short method

1. Open the Performance Profiler and play the scene. Note the frame time and the draw calls.
2. If the floor of the graph is high, look at draw calls and entity counts first, then at what the scene's components do every frame.
3. If the floor is fine and there are spikes, watch the GC collection counts while playing. Spikes that line up with gen2 collections are allocations; spikes that line up with a scene or asset load are loading, which `voltage loading` breaks down.
4. For spikes that are rare, add frame-drop detection so the game records them for you.
