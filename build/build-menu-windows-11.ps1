# Builds what puts "Imprimir com MultiPrint" in the first File Explorer menu of Windows 11, in <Out>\menu-windows-11:
#   x64\MultiPrint.Shell.dll, arm64\MultiPrint.Shell.dll   the command (src\MultiPrint.Shell, Visual C++)
#   MultiPrint-x64.msix, MultiPrint-arm64.msix             identity packages (installer\menu-windows-11, MakeAppx)
#   MultiPrint.cer                                         the public certificate of their signature
# MultiPrint registers the package of the computer's processor on Windows 11 (src\MultiPrint\Shell\Windows11Menu.cs).
#
# The packages are signed with a certificate made here for this build only: its private key exists only while
# this script runs (never saved to a certificate store; the temporary .pfx is deleted at the end). MultiPrint
# trusts MultiPrint.cer only for the Windows user who registers the package (Cert:\CurrentUser\TrustedPeople).
#
# Needs Visual Studio or its Build Tools with the C++ tools (x64; ARM64 too, or the arm64 files are left out)
# and the Windows SDK (MakeAppx, SignTool). Example:
#   powershell -ExecutionPolicy Bypass -File build\build-menu-windows-11.ps1 -Version 1.2.0
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Out
)

$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Versão inválida: '$Version' (use o formato 1.2.3)." }
$Root = Split-Path -Parent $PSScriptRoot
if (-not $Out) { $Out = [IO.Path]::Combine($Root, 'src', 'MultiPrint', 'bin', 'Release') }
$Source = [IO.Path]::Combine($Root, 'src', 'MultiPrint.Shell')
$Template = [IO.Path]::Combine($Root, 'installer', 'menu-windows-11')
$Dest = [IO.Path]::Combine($Out, 'menu-windows-11')
$Publisher = 'CN=MultiPrint' # the Publisher of AppxManifest.xml: the certificate's subject must be the same

# ---------------------------------------------------------------- tools
$vswhere = [IO.Path]::Combine(${env:ProgramFiles(x86)}, 'Microsoft Visual Studio', 'Installer', 'vswhere.exe')
if (-not (Test-Path $vswhere)) { throw 'Visual Studio não encontrado (vswhere.exe): instale o Visual Studio ou as Build Tools com C++.' }
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'Ferramentas de C++ do Visual Studio (x64) não encontradas.' }
$vcvars = [IO.Path]::Combine($vs, 'VC', 'Auxiliary', 'Build', 'vcvarsall.bat')
$targets = [ordered]@{ x64 = 'x64' }
if (& $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.ARM64 -property installationPath) {
    $targets['arm64'] = 'x64_arm64'
}
else {
    Write-Warning 'Ferramentas de C++ para ARM64 não encontradas: o menu do Windows 11 fica sem a versão ARM64.'
}

$kits = [IO.Path]::Combine(${env:ProgramFiles(x86)}, 'Windows Kits', '10', 'bin')
$sdk = Get-ChildItem $kits -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match '^10\.\d+\.\d+\.\d+$' -and (Test-Path ([IO.Path]::Combine($_.FullName, 'x64', 'makeappx.exe'))) } |
    Sort-Object { [Version]$_.Name } | Select-Object -Last 1
if (-not $sdk) { throw 'Windows SDK não encontrado (makeappx.exe).' }
$makeappx = [IO.Path]::Combine($sdk.FullName, 'x64', 'makeappx.exe')
$signtool = [IO.Path]::Combine($sdk.FullName, 'x64', 'signtool.exe')
Write-Host "Visual C++: $vs"
Write-Host "Windows SDK: $($sdk.Name)"

$work = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'multiprint-menu-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $work | Out-Null
if (Test-Path $Dest) { Remove-Item -Recurse -Force $Dest }
New-Item -ItemType Directory -Force -Path $Dest | Out-Null
try {
    # ------------------------------------------------------------ MultiPrint.Shell.dll
    $numbers = $Version.Replace('.', ',') + ',0'
    [IO.File]::WriteAllText([IO.Path]::Combine($work, 'version.h'),
        "#define MULTIPRINT_VERSION_NUMBERS $numbers`r`n#define MULTIPRINT_VERSION_TEXT `"$Version`"`r`n")
    $cpp = [IO.Path]::Combine($Source, 'MultiPrintShell.cpp')
    $def = [IO.Path]::Combine($Source, 'MultiPrintShell.def')
    $rc = [IO.Path]::Combine($Source, 'MultiPrintShell.rc')
    foreach ($arch in $targets.Keys) {
        $obj = [IO.Path]::Combine($work, $arch)
        $bin = [IO.Path]::Combine($Dest, $arch)
        New-Item -ItemType Directory -Force -Path $obj, $bin | Out-Null
        $dll = [IO.Path]::Combine($bin, 'MultiPrint.Shell.dll')
        $compile = "rc /nologo /I `"$work`" /fo version.res `"$rc`" && " +
            "cl /nologo /utf-8 /O2 /MT /W4 /GS /guard:cf /EHs-c- /GR- /DUNICODE /D_UNICODE /LD `"$cpp`" version.res " +
            "/link /DEF:`"$def`" /OUT:`"$dll`" /IMPLIB:MultiPrint.Shell.lib /GUARD:CF /DYNAMICBASE /NXCOMPAT " +
            "ole32.lib oleaut32.lib uuid.lib advapi32.lib user32.lib"
        cmd /c "call `"$vcvars`" $($targets[$arch]) >nul && cd /d `"$obj`" && $compile"
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path $dll)) { throw "Falha ao compilar MultiPrint.Shell.dll ($arch)." }
        Write-Host "MultiPrint.Shell.dll ($arch): $((Get-Item $dll).Length) bytes"
    }

    # ------------------------------------------------------------ identity packages
    $manifest = [IO.File]::ReadAllText([IO.Path]::Combine($Template, 'AppxManifest.xml'))
    $packages = @()
    foreach ($arch in $targets.Keys) {
        $stage = [IO.Path]::Combine($work, "pacote-$arch")
        New-Item -ItemType Directory -Force -Path $stage | Out-Null
        Copy-Item ([IO.Path]::Combine($Template, 'Assets')) $stage -Recurse
        $text = $manifest.Replace('$(Version)', "$Version.0").Replace('$(Architecture)', $arch)
        [IO.File]::WriteAllText([IO.Path]::Combine($stage, 'AppxManifest.xml'), $text, (New-Object Text.UTF8Encoding $false))
        $package = [IO.Path]::Combine($Dest, "MultiPrint-$arch.msix")
        # /nv: the DLL named in the manifest is not in the package but in the MultiPrint folder (external location).
        & $makeappx pack /o /nv /d $stage /p $package | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "Falha ao gerar $package." }
        $packages += $package
    }

    # ------------------------------------------------------------ signature, with a certificate of this build only
    $rsa = [Security.Cryptography.RSA]::Create(3072)
    $request = New-Object Security.Cryptography.X509Certificates.CertificateRequest($Publisher, $rsa,
        [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $request.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509BasicConstraintsExtension($false, $false, 0, $true)))
    $request.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509KeyUsageExtension(
        [Security.Cryptography.X509Certificates.X509KeyUsageFlags]::DigitalSignature, $true)))
    $usages = New-Object Security.Cryptography.OidCollection
    $usages.Add((New-Object Security.Cryptography.Oid '1.3.6.1.5.5.7.3.3')) | Out-Null # code signing
    $request.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension($usages, $false)))
    $request.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509SubjectKeyIdentifierExtension($request.PublicKey, $false)))
    $now = [DateTimeOffset]::UtcNow
    $certificate = $request.CreateSelfSigned($now.AddDays(-1), $now.AddYears(30))
    $password = [Guid]::NewGuid().ToString('N')
    $pfx = [IO.Path]::Combine($work, 'assinatura.pfx')
    try {
        [IO.File]::WriteAllBytes($pfx, $certificate.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $password))
        foreach ($package in $packages) {
            & $signtool sign /q /fd SHA256 /f $pfx /p $password $package | Out-Host
            if ($LASTEXITCODE -ne 0) { throw "Falha ao assinar $package." }
        }
    }
    finally {
        Remove-Item -Force $pfx -ErrorAction SilentlyContinue
        $rsa.Dispose()
    }
    [IO.File]::WriteAllBytes([IO.Path]::Combine($Dest, 'MultiPrint.cer'),
        $certificate.Export([Security.Cryptography.X509Certificates.X509ContentType]::Cert))
    Write-Host "Pacotes do menu do Windows 11 ($($targets.Keys -join ', ')), assinados pelo certificado $($certificate.Thumbprint)"
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
