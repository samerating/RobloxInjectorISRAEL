# RobloxInjectorISRAEL

Simple Windows DLL injector for Roblox. Finds `RobloxPlayerBeta` / `RobloxPlayer`, writes a Unicode DLL path into the target process and loads it with `LoadLibraryW`. Falls back to `NtCreateThreadEx` if `CreateRemoteThread` is blocked.

**UNC: 100%**

## Usage

```
RobloxInjector.exe "path\to\your.dll"
```

With no argument it looks for `inject.dll` next to the executable. The injector requests administrator privileges and waits up to 15 seconds for Roblox to start.

Use `RobloxInjector.exe` for 64-bit Roblox and `RobloxInjector32.exe` for 32-bit. The DLL architecture must match. Paths with Cyrillic characters are supported.

## Build

```
csc /nologo /target:exe /platform:x64 /win32manifest:RobloxInjector.manifest /out:RobloxInjector.exe RobloxInjector.cs
csc /nologo /target:exe /platform:x86 /win32manifest:RobloxInjector.manifest /out:RobloxInjector32.exe RobloxInjector.cs
```

## Contributors

- samerating
- OpenCode (AI agent)
