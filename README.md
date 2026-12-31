# Kiln Engine
A very opinionated C#/.NET game engine using Silk.NET

## Context -- What am I looking at here?
Kiln is a game engine built on Silk.NET. A personal challenge and my first proper project.
The goal is a generic, code-first game engine equipped with the base facilities for any implementation.
The world model is currently an ECS-oriented design with an Entity facade over it for easier access, so games can treat Entities like objects.

## Status
Current: Phase 0: Design and Scaffolding
Bunch of design documents. Very early namespacing and stubs.
Pending: SDD specs.

### Initial roadmap -- To Be Finalized
 - [ ] Phase 0 - Design and Scaffolding: Design docs, SDD specs, namespacing, early stubs.
 - [ ] Phase 1 - Main loop: GLFW window, Logic & Render thread entry points, module initialisation, Input stub. Real-time and Stepped clocks, delta time, step phases (UI -> Game services -> ISystems/World). Profiler and metrics. Imgui runtime debug GUI.
 - [ ] Phase 2 - Render layer abstractions: Universal render interface for the rest of the engine, backends are abstracted away (Vulkan, OpenGL...). RenderManager, IRenderBackend, Render Commands, VRAM resource manager (resource uploading and index-keeping), instancing. First backend is {OpenGL/Vulkan} DECISION PENDING.
 Dummy resource system and worldscene system for testing. Game-owned render passes/stages. Multi-view rendering. Per-frame immediate mode rendering API. Expands Render thread.
 - [ ] Phase 3 - Input & settings: Static Input accessor class, represents input state for a step. Built on each iteration of main loop, written at the start of a logic step  and cleared at the end. Input.Mouse, Input.Keyboard.
 Bindings abstraction (Input.Binds)
 Settings system, register structs as compose time. Custom settings formats (encoder/decoder classes)
 - [ ] Phase 4 - WorldScene ECS: World class, Component system and dense stores. Transform hierarchy. Systems (ISystem), registration and tick. Expands Logic thread.
 Serialisation. Save/load.
 - [ ] Phase 5 - Resource Manager & providers: Unified resource management backend. Load meshes, sounds, textures, materials, shaders. Resource streaming, caching and preloading. Resource providers for game-defined formats (i.e. something like Source VPKs)
 - [ ] Phase 6 - Sound module

## Project structure

## Building

## Contributing
Kiln is an open-source project. Contributions are welcome and every PR will get a human review.
The design isn't fully set in stone, so feel free to open an issue or discussion before proposing large changes.
This way you don't spend months writing something big that might get tons of notes.

Please make sure to stick to guidelines as outlined in CONTRIBUTING.md
> [!NOTE]
> write CONTRIBUTING.md


### AI use policy
As a general rule of thumb, I will not turn down AI **assisted** pull requests and changes.

Pull requests authored entirely by AI without human supervision or guidance may be closed without a detailed review.

Your PR must include:
- a detailed, hand-written description of changes and their purpose
- a disclaimer of if and where AI was used and to which degree

You must also be able to explain your reasoning behind a change and answer questions brought up during the review process.

Much of the early design was researched and written with AI assistance. I'm in the process of stripping out any offending docs, reviewing design choices, and rewriting code where necessary.