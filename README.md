# LADDER.KSE

LADDER.KSE is a streamlined, purpose-built ladder diagram editor and simulator for Windows. You can create rungs; add NO/NC contacts, level sensors, coils, LEDs, and motor outputs; change input states in real time; and automatically generate program code from your circuits. The application starts in English and can be switched to Turkish from the top menu.

## Features

- Create and delete an unlimited number of rungs
- Add NO contacts, NC contacts, coils, LEDs, and motors to rungs
- Move elements left or right within a rung
- Edit symbol names and PLC addresses
- Contacts with the same address share a common input state
- Automatically match the addresses of contacts and coils/outputs with the same symbol name
- Contacts named after a coil automatically follow the output’s `0/1` state
- Add a parallel branch below the selected contact to create a seal-in circuit
- Add, move, and delete series contacts within parallel branches
- TON (on-delay) timers with adjustable PT values in seconds
- Automatically linked NO and NC contacts that monitor the timer’s `Done` bit
- Live `IN`, `ET`, `PT`, and `Done` timer states during simulation
- Tank level simulation (`0–100%`)
- Automatic LOW (`0–20%`) and HIGH (`80–100%`) sensors based on the tank level
- Contacts with the same label as a LOW/HIGH sensor automatically follow the sensor’s address and `0/1` state
- Rename elements directly inside a rung by double-clicking their names and pressing `Enter`
- Clearly visible **Start/Stop Simulation** control
- Color-coded `0 · LOW · OFF` / `1 · HIGH · ON` input indicators
- Clear `0 · OFF` / `1 · ON` state displayed on coils
- Blinking LED and rotating motor animations when the corresponding output label is energized
- English and Turkish interface, with English as the default language
- Compact, neutral-colored desktop interface inspired by classic engineering software
- Structured Text generation based on IEC 61131-3 logic
- Arduino C code generation
- Copy generated code to the clipboard or save it to a file
- Save and reopen projects in `.ladder.json` format
- Keyboard shortcuts: `Ctrl+S` to save and `Delete` to remove the selected element
- **Undo** button in the top toolbar and `Ctrl+Z` support for undoing the last 100 design changes

## Running the Application

The ready-to-use Windows x64 package can be downloaded from the repository’s **Releases** section. The package is self-contained and does not require a separate .NET installation. In a local copy of the source folder, the application is located at `release/LadderKSE.exe`.

## Running from Source

Requirements:

- Windows 10 or Windows 11
- .NET 10 SDK

```powershell
dotnet run --project src/LadderLab.Desktop/LadderLab.Desktop.csproj
```

Release build:

```powershell
dotnet build src/LadderLab.Desktop/LadderLab.Desktop.csproj -c Release
```

Self-contained, single-file Windows package:

```powershell
dotnet publish src/LadderLab.Desktop/LadderLab.Desktop.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false
```

## Usage

1. Select an existing rung or create one using the **New Rung** button.
2. Add a **NO Contact**, **NC Contact**, **Coil**, **LED**, or **Motor** from the toolbox.
3. Select an element to change its symbol name and PLC address. If you use the same symbol name for a coil/output and a contact, their addresses are matched automatically.
4. Press **Start Simulation** on the top toolbar.
5. Change input states using the clear `0/1` button on each contact card, then observe the outputs and animations.  
   To create a seal-in circuit, select the START contact and add a **Parallel Branch**; the output in the rung is automatically assigned to the branch contact.  
   For level-control applications, add LOW/HIGH sensors and move the tank-level slider.  
   For delayed operation, add a **TON Timer** to a rung, set its PT duration in seconds from the properties panel, and use a **Done Bit NO/NC** contact with the same label in another rung.
6. Get the generated Structured Text or Arduino C code from the right-hand panel.
7. Use **Save Project** to save your work and reopen it later.

## Project Structure


ladder-kse/
├─ src/LadderLab.Desktop/   WPF source code
├─ release/                 Ready-to-use Windows application
├─ examples/                Example ladder projects
├─ docs/                    Promotional images
├─ LadderKSE.slnx           Visual Studio solution
└─ CHANGELOG.md             Release notes
```

## Current Limitations

- This version supports series elements and parallel branches below contacts.
- The demo version includes only TON timers; TOF and TP timers have not yet been implemented.
- Counters and SET/RESET coils have not yet been implemented.
- Before deploying the generated code to a real PLC, it must be validated according to the addressing rules of the target hardware.
