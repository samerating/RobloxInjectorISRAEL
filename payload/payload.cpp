#include <windows.h>
#include <cstdio>
#include <cstdlib>

// Self-contained payload. The injector extracts this DLL from its own resources
// and loads it into Roblox, so no separate DLL file is needed on disk.
//
// The script text is written by the injector to %TEMP%\israelpasta_script.lua.
// Real Lua execution needs a version-specific Roblox Lua hook; that code goes
// in ExecuteScript below.

static void WriteResult(const char* sMessage)
{
	char szTemp[MAX_PATH] = {};
	if (!GetEnvironmentVariableA("TEMP", szTemp, MAX_PATH))
		return;

	char szOut[MAX_PATH] = {};
	snprintf(szOut, MAX_PATH, "%s\\israelpasta_result.txt", szTemp);

	FILE* pFile = fopen(szOut, "w");
	if (!pFile)
		return;
	fprintf(pFile, "RobloxInjectorISRAEL payload\n%s\n", sMessage);
	fclose(pFile);
}

static void ExecuteScript(const char* pScript, size_t uLength)
{
	// TODO: plug a Roblox Lua executor here (luaL_loadstring on the real VM).
	char szMessage[128] = {};
	snprintf(szMessage, sizeof(szMessage), "script received: %u bytes", (unsigned)uLength);
	WriteResult(szMessage);
}

extern "C" __declspec(dllexport) void RunScript()
{
	WriteResult("RunScript called");
}

BOOL APIENTRY DllMain(HMODULE hModule, DWORD uReason, LPVOID lpReserved)
{
	if (uReason == DLL_PROCESS_ATTACH)
	{
		DisableThreadLibraryCalls(hModule);

		char szTemp[MAX_PATH] = {};
		if (GetEnvironmentVariableA("TEMP", szTemp, MAX_PATH))
		{
			char szScript[MAX_PATH] = {};
			snprintf(szScript, MAX_PATH, "%s\\israelpasta_script.lua", szTemp);

			FILE* pFile = fopen(szScript, "rb");
			if (pFile)
			{
				fseek(pFile, 0, SEEK_END);
				long lLength = ftell(pFile);
				rewind(pFile);

				char* pBuffer = (char*)malloc((size_t)lLength + 1);
				if (pBuffer)
				{
					size_t uRead = fread(pBuffer, 1, (size_t)lLength, pFile);
					pBuffer[uRead] = '\0';
					ExecuteScript(pBuffer, uRead);
					free(pBuffer);
				}
				fclose(pFile);
			}
			else
				WriteResult("script file not found");
		}
	}

	return TRUE;
}
