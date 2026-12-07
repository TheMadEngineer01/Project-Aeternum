#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [Parameter(Mandatory)][string]$UmmArchive,
    [Parameter(Mandatory)][string]$Destination
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0

$managed = 'PillarsOfEternity_Data/Managed'
$gameDll = "$managed/Assembly-CSharp.dll"
$archiveHash = '82E56D1BD935281F36796EF173160BFAF387EE3C361CD2922EB0009B1702E74A'
$configHash = 'B02F4D0C0E8F0130AEC98111355C131AD0D93D00CBAC95D016C504E97F0CE021'
$profiles = @{
    '89E31B3AB3297743388A957304046DB92E7989AE5872D2FE72493FE48B453850' = @{
        Name = 'GOG'
        TransformedHash = '788980C8802E4E93AA22C4ED93449643F3C464F6BEDF1329A5D9E06EB4770095'
        GameFiles = [ordered]@{
            'PillarsOfEternity.exe' = '549887774DC591B906F846FCB87A30A0EB95164F3A1770DC0725B24F52E11B7D'
            "$managed/Assembly-CSharp-firstpass.dll" = '1624F97C97FA3FF931DCB4C617B5430D7A34F3D22ECC0C5D295688AC6138730E'
        }
    }
    '92E9574EEDB9E94993808A870B7A1014E953BE06FF3004BC72D056102CF9EC22' = @{
        Name = 'Steam'
        TransformedHash = '246455260EC5DD0406B2826EDC3F901AC2657AE095F993B71C23DC2D7DED5DCD'
        GameFiles = [ordered]@{
            'PillarsOfEternity.exe' = '6B2C946CAD83145F3463A0ABA21AF1A20293B8547EEF0EC3FC0D28D4EE14F9B6'
            "$managed/Assembly-CSharp-firstpass.dll" = '76395EEBF369A32462E19B17C06F464B8ED8445AF0985CC492B681920E55D00A'
            'steam_api64.dll' = 'A44E5537939AE4EEBC69000589AA9B2437A667813A1657CC779198BAE9B815A9'
            'SteamworksNative.dll' = '8FB1696E0946FDEB87980D8D61B3E5F06223D3734E7368C2AEBC4ACDD02ED922'
        }
    }
}
$commonGameFiles = [ordered]@{
    'UnityPlayer.dll' = '86BB8B0DC47662E984C1454785DEBEDF423B3270B55ACD2D55EB8EA7417C8F4B'
    'MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll' = 'AFFD0A2D897897901A41CDD1DDC2D754B81B739DAD32F532F3374AA53BCD2BCC'
    'BepInEx/core/BepInEx.dll' = '780F175821781C14FDC349BF214603B7BAB594AC556AECB1F6679B80248133F0'
    'BepInEx/core/0Harmony.dll' = '1A21CC03424FC82C3DD1346905D16494536B9595AE4162228D99FB7C285C1031'
}
$archiveFiles = [ordered]@{
    'Console.exe' = @{ Length=45056; Hash='998ACA381018489DE6B8E056AADC78C7B6F8589A11DCDC82EA5C0F180F8C1904' }
    'dnlib.dll' = @{ Length=1136128; Hash='54C7968CFBDDA0E9FDDFA0F844D2DBEF3BB3A5A4D2D7462D5413EAC3FD0614CA' }
    'UnityModManager.dll' = @{ Length=204800; Hash='C5ED5617457F597D7BEFB272F9FE311D7128C647FD427A114C197BEA13475239' }
    'UnityModManager.xml' = @{ Length=46099; Hash='17F3935444D3FA6D95F3754C522062A8A510BBF5682A659C35E1E0C2248C7BA8' }
    'UnityModManagerConfig.xml' = @{ Length=58395; Hash='30445BF36575E0CE42F241365B853D25935AF1C9B2C18F32B3B29F8586396C06' }
}

function Get-BytesSha256([byte[]]$Bytes) {
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Bytes))
}

function Assert-LocalPath([IO.FileSystemInfo]$Item) {
    $entry = $Item
    while ($entry) {
        if ($entry.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Linked input or output paths are not supported.' }
        $entry = if ($entry -is [IO.FileInfo]) { $entry.Directory } else { $entry.Parent }
    }
}

function Read-AllowedUmmMembers([IO.FileInfo]$File) {
    # The stream stays open across the digest and member reads. ZIP names never determine output paths.
    $stream = [IO.FileStream]::new($File.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        if ($stream.Length -gt 4MB -or [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) -cne $archiveHash) {
            throw 'The UMM ZIP does not match the reviewed 0.33.4 package.'
        }
        $stream.Position = 0
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read, $true)
        try {
            $result = @{}
            foreach ($name in $archiveFiles.Keys) {
                $allowedPath = "UnityModManagerInstaller/$name"
                $hits = @($zip.Entries | Where-Object FullName -CEQ $allowedPath)
                $expected = $archiveFiles[$name]
                if ($hits.Count -ne 1 -or $hits[0].Length -ne $expected.Length -or
                    (($hits[0].ExternalAttributes -shr 16) -band 0xF000) -eq 0xA000) {
                    throw 'An approved UMM ZIP member is missing or differs in structure.'
                }
                $member = $hits[0].Open()
                try {
                    $buffer = [byte[]]::new($expected.Length)
                    $member.ReadExactly($buffer)
                    if ($member.ReadByte() -ne -1 -or (Get-BytesSha256 $buffer) -cne $expected.Hash) {
                        throw 'An approved UMM ZIP member does not match its digest.'
                    }
                    $result.Add($name, $buffer)
                } finally { $member.Dispose() }
            }
            return $result
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }
}

function Convert-UmmGameConfig([byte[]]$Config) {
    $settings = [Xml.XmlReaderSettings]::new()
    $settings.DtdProcessing = [Xml.DtdProcessing]::Prohibit
    $settings.XmlResolver = $null
    $settings.MaxCharactersInDocument = 60000
    $buffer = [IO.MemoryStream]::new($Config, $false)
    $reader = [Xml.XmlReader]::Create($buffer, $settings)
    try {
        $xml = [Xml.XmlDocument]::new()
        $xml.XmlResolver = $null
        $xml.Load($reader)
    } finally { $reader.Dispose(); $buffer.Dispose() }
    $nodes = @($xml.SelectNodes('/Config/GameInfo[@Name="Pillars of Eternity"]'))
    if ($nodes.Count -ne 1) { throw 'The reviewed Pillars of Eternity UMM profile is missing.' }
    $fieldNames = 'Folder', 'ModsDirectory', 'ModInfo', 'GameExe', 'EntryPoint', 'StartingPoint', 'UIStartingPoint', 'MinimalManagerVersion', 'HarmonyVersion'
    $fields = @($nodes[0].ChildNodes | Where-Object NodeType -eq ([Xml.XmlNodeType]::Element))
    if (($fields.Name -join '|') -cne ($fieldNames -join '|')) { throw 'The reviewed UMM profile fields differ.' }

    $render = [Xml.XmlWriterSettings]::new()
    $render.Encoding = [Text.UTF8Encoding]::new($false)
    $render.Indent = $true
    $render.NewLineChars = "`r`n"
    $result = [IO.MemoryStream]::new()
    try {
        $writer = [Xml.XmlWriter]::Create($result, $render)
        try {
            $writer.WriteStartElement('Config')
            $writer.WriteAttributeString('xmlns', 'xsi', $null, 'http://www.w3.org/2001/XMLSchema-instance')
            $writer.WriteAttributeString('xmlns', 'xsd', $null, 'http://www.w3.org/2001/XMLSchema')
            $writer.WriteAttributeString('Name', 'Pillars of Eternity')
            foreach ($field in $fields) { $writer.WriteElementString($field.Name, $field.InnerText) }
            $writer.WriteEndElement()
        } finally { $writer.Dispose() }
        return ,$result.ToArray()
    } finally { $result.Dispose() }
}

function Convert-UmmGameAssembly([byte[]]$CleanGame, [byte[]]$VendorMetadata) {
    # These two records implement the MIT-licensed upstream UMM assembly-mode entry point.
    # Console.exe is only PE input to dnlib. It is never loaded into the CLR or executed.
    $game = [dnlib.DotNet.ModuleDefMD]::Load($CleanGame)
    $starterSource = [dnlib.DotNet.ModuleDefMD]::Load($VendorMetadata)
    $markerSource = [dnlib.DotNet.ModuleDefMD]::Load($VendorMetadata)
    $output = [IO.MemoryStream]::new()
    try {
        $marker = @($markerSource.Types | Where-Object FullName -CEQ 'UnityModManagerNet.Marks.IsDirty')
        $starter = @($starterSource.Types | Where-Object FullName -CEQ 'UnityModManagerNet.Injection.UnityModManagerStarter')
        $state = @($game.Types | Where-Object FullName -CEQ 'GameState')
        if ($marker.Count -ne 1 -or $starter.Count -ne 1 -or $state.Count -ne 1) { throw 'Unexpected game or UMM bootstrap metadata.' }
        $initializer = @($state[0].Methods | Where-Object IsStaticConstructor)
        $start = @($starter[0].Methods | Where-Object { $_.Name -ceq 'Start' -and $_.IsStatic -and $_.HasBody })
        if ($initializer.Count -ne 1 -or !$initializer[0].HasBody -or $start.Count -ne 1) { throw 'Unexpected UMM assembly-mode target.' }
        $instructions = $initializer[0].Body.Instructions
        if ($instructions.Count -lt 2 -or $instructions[$instructions.Count - 1].OpCode.Code -ne [dnlib.DotNet.Emit.Code]::Ret) {
            throw 'Expected the verified GameState static initialization return.'
        }
        if (!$markerSource.Types.Remove($marker[0]) -or !$starterSource.Types.Remove($starter[0])) {
            throw 'Could not isolate the two UMM metadata records.'
        }
        $game.Types.Add($marker[0])
        $game.Types.Add($starter[0])
        $instructions.Insert($instructions.Count - 1, [dnlib.DotNet.Emit.OpCodes]::Call.ToInstruction($start[0]))
        $game.Write($output)
        return ,$output.ToArray()
    } finally { $output.Dispose(); $game.Dispose(); $starterSource.Dispose(); $markerSource.Dispose() }
}

if (!$IsWindows) { throw 'This staging tool requires a qualified Windows profile.' }
$root = Get-Item -LiteralPath $GameRoot
$zipFile = Get-Item -LiteralPath $UmmArchive
if ($root -isnot [IO.DirectoryInfo] -or $zipFile -isnot [IO.FileInfo]) { throw 'Supply one game directory and one local UMM ZIP file.' }
Assert-LocalPath $root
Assert-LocalPath $zipFile
if (![IO.Path]::IsPathFullyQualified($Destination)) { throw 'Supply an absolute path for a fresh overlay destination.' }
$target = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Destination))
if (Test-Path -LiteralPath $target) { throw 'Choose a fresh overlay destination.' }
$parent = Get-Item -LiteralPath ([IO.Path]::GetDirectoryName($target))
if ($parent -isnot [IO.DirectoryInfo]) { throw 'The overlay destination must have an existing parent directory.' }
Assert-LocalPath $parent
for ($directory = $parent; $directory; $directory = $directory.Parent) {
    if ($directory.FullName.Equals($root.FullName, [StringComparison]::OrdinalIgnoreCase) -or
        (Test-Path -LiteralPath (Join-Path $directory.FullName 'PillarsOfEternity.exe')) -or
        (Test-Path -LiteralPath (Join-Path $directory.FullName $gameDll))) {
        throw 'The overlay destination must be outside every game installation.'
    }
}

$original = Get-Item -LiteralPath (Join-Path $root.FullName $gameDll)
Assert-LocalPath $original
$clean = [IO.File]::ReadAllBytes($original.FullName)
$cleanHash = Get-BytesSha256 $clean
$profile = $profiles[$cleanHash]
if ($null -eq $profile) { throw 'The game assembly does not match a qualified clean GOG or Steam 3.10.0.90434 profile.' }
if (Test-Path -LiteralPath (Join-Path $root.FullName "$managed/UnityModManager")) {
    throw 'Use a clean BepInEx game copy with no existing UMM runtime directory.'
}
foreach ($entry in @($commonGameFiles.GetEnumerator()) + @($profile.GameFiles.GetEnumerator())) {
    $inputFile = Get-Item -LiteralPath (Join-Path $root.FullName $entry.Key)
    Assert-LocalPath $inputFile
    if ((Get-FileHash -LiteralPath $inputFile.FullName).Hash -cne $entry.Value) {
        throw "The required $($profile.Name) or BepInEx profile file differs: $($entry.Key)"
    }
}

$members = Read-AllowedUmmMembers $zipFile
$qualifiedDnlib = [Reflection.Assembly]::Load($members['dnlib.dll'])
if ($qualifiedDnlib.GetName().Name -cne 'dnlib' -or $qualifiedDnlib.GetName().Version.ToString() -cne '3.1.0.0') {
    throw 'The metadata tooling assembly identity differs.'
}
[byte[]]$transformed = Convert-UmmGameAssembly $clean $members['Console.exe']
[byte[]]$config = Convert-UmmGameConfig $members['UnityModManagerConfig.xml']
if ((Get-BytesSha256 $transformed) -cne $profile.TransformedHash -or (Get-BytesSha256 $config) -cne $configHash) {
    throw 'The generated assembly or configuration does not match the independently qualified overlay.'
}

$manager = "$managed/UnityModManager"
$overlay = [ordered]@{
    $gameDll = $transformed
    "$manager/Config.xml" = $config
    "$manager/dnlib.dll" = $members['dnlib.dll']
    "$manager/UnityModManager.dll" = $members['UnityModManager.dll']
    "$manager/UnityModManager.xml" = $members['UnityModManager.xml']
}

# Stage only a fresh overlay. Verified source and game inputs remain read-only.
$stage = New-Item -ItemType Directory -Path $target
Assert-LocalPath $stage
$null = New-Item -ItemType Directory -Path (Join-Path $target $manager) -Force
$manifest = foreach ($relative in $overlay.Keys) {
    $path = Join-Path $target $relative
    $file = [IO.FileStream]::new($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $file.Write($overlay[$relative]) } finally { $file.Dispose() }
    $hash = (Get-FileHash -LiteralPath $path).Hash
    if ($hash -cne (Get-BytesSha256 $overlay[$relative])) { throw 'Overlay readback differed.' }
    [pscustomobject]@{ Name=$relative; SHA256=$hash }
}
[pscustomobject]@{
    Status = 'Qualified byte-identical private overlay'
    Profile = "Pillars of Eternity 3.10.0.90434 $($profile.Name) Windows x64, BepInEx 5.4.23.6, UMM 0.33.4 Assembly mode"
    CleanAssemblySHA256 = $cleanHash
    UmmArchiveSHA256 = $archiveHash
    Members = @($manifest)
}
