# RobloxInjector

Simple Windows DLL injector for Roblox. Finds `RobloxPlayerBeta` / `RobloxPlayer`, writes the DLL path into the target process and loads it with `LoadLibraryA`.

## Usage

```
RobloxInjector.exe "path\to\your.dll"
```

With no argument it looks for `inject.dll` next to the executable.

## Build

```
csc /nologo /target:exe /platform:x64 /out:RobloxInjector.exe RobloxInjector.cs
```
