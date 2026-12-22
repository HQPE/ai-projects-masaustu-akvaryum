<#
    Akvaryum: görev çubuğunun üstünde yaşayan balıklar (ai-projects-masaustu-akvaryum)
    Kurulum gerektirmez. Başlatmak için Akvaryum.vbs dosyasına çift tıkla; kapatmak için sağ alttaki simgeden "Çıkış".
#>
$ErrorActionPreference = 'Stop'
$Here = Split-Path -Parent $MyInvocation.MyCommand.Path
try {
    $src = [IO.File]::ReadAllText((Join-Path $Here 'Akvaryum.cs'), [Text.Encoding]::UTF8)
    Add-Type -TypeDefinition $src -Language CSharp -ReferencedAssemblies System.Windows.Forms, System.Drawing -IgnoreWarnings
    [AkvaryumApp.App]::Run($MyInvocation.MyCommand.Path)
} catch {
    Add-Content -LiteralPath (Join-Path $Here 'akvaryum-hata.log') -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + '  ' + ($_ | Out-String)) -Encoding UTF8
}