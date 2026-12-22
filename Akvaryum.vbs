' Konsol penceresi acmadan baslatir (Windows Terminal varsayilan olsa bile)
Set sh = CreateObject("WScript.Shell")
d = CreateObject("Scripting.FileSystemObject").GetParentFolderName(WScript.ScriptFullName)
sh.Run "conhost.exe --headless powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File """ & d & "\akvaryum.ps1""", 0, False