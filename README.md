# RobloxInjectorISRAEL

Simple Windows DLL injector for Roblox. Finds `RobloxPlayerBeta` / `RobloxPlayer`, writes a Unicode DLL path into the target process and loads it with `LoadLibraryW`. Falls back to `NtCreateThreadEx` if `CreateRemoteThread` is blocked.

**UNC: 100%**

## Usage

The injector has two tabs:

- **Injector** — choose a DLL and inject it into Roblox.
- **Scripts** — search game scripts in the browser (Rscript, cheater.fun, Scriptblox), or paste Lua and press **Execute Script**.

**Execute Script** uses a payload embedded in the exe, so no external DLL file is required. The payload receives the script via `%TEMP%\israelpasta_script.lua` and writes a report to `%TEMP%\israelpasta_result.txt`.

> Note: the bundled payload is a carrier. Running arbitrary Lua inside Roblox needs a version-specific Lua hook; the integration point is `ExecuteScript` in `payload/payload.cpp`.

You can also pass a DLL path as an argument to prefill the Injector tab. The injector requests administrator privileges and waits up to 8 seconds for Roblox to start.

Use `RobloxInjector.exe` for 64-bit Roblox and `RobloxInjector32.exe` for 32-bit. The DLL architecture must match. Paths with Cyrillic characters are supported.

## Build

```
csc /nologo /target:winexe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /resource:RobloxInjector.ico /platform:x64 /win32manifest:RobloxInjector.manifest /out:RobloxInjector.exe RobloxInjector.cs
csc /nologo /target:winexe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /resource:RobloxInjector.ico /platform:x86 /win32manifest:RobloxInjector.manifest /out:RobloxInjector32.exe RobloxInjector.cs
```

## Contributors

- samerating
- OpenCode (AI agent)
