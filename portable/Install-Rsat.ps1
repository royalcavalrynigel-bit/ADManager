# Windows PowerShell 5.1. No changes to remoting, update policy or execution policy.
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_.-]*$')][string]$Target,
    [Parameter(Mandatory)][string]$StatusFile,
    [string]$Source
)
$ErrorActionPreference='Stop'
$session=$null
$stage=$null
$code=1
function Write-Stage([string]$Text){
    Add-Content -LiteralPath $StatusFile -Encoding UTF8 -Value ($Text -replace '[\r\n]+',' ')
}
function Invoke-TargetStep([scriptblock]$Step,[object[]]$Values=@()){
    if($session){
        $parameters=@{Session=$session;ScriptBlock=$Step;ErrorAction='Stop'}
        if($Values.Count){$parameters.ArgumentList=$Values}
        Invoke-Command @parameters
    }
    else{& $Step @Values}
}
try {
    if($Target -ne $env:COMPUTERNAME){
        Write-Stage "Подключение к $Target через WinRM с текущей учётной записью"
        $session=New-PSSession -ComputerName $Target -SessionOption (New-PSSessionOption -OpenTimeout 12000)
    }
    $cap='Rsat.ActiveDirectory.DS-LDS.Tools~~~~0.0.1.0'
    $info=Invoke-TargetStep {
        param($name)
        $ErrorActionPreference='Stop'
        $principal=New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
        if(!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Нет прав локального администратора на целевом ПК.'}
        $os=Get-CimInstance Win32_OperatingSystem
        $server=$os.ProductType -ne 1
        if($server){
            if([int]$os.BuildNumber -lt 14393){throw "Неподдерживаемая серверная сборка $($os.Version)"}
            $installed=(Get-WindowsFeature -Name RSAT-AD-Tools).Installed
        }else{
            if([int]$os.BuildNumber -lt 17763){throw "Для Windows $($os.Version) недоступна установка RSAT через FoD."}
            $edition=Get-ItemPropertyValue -Path 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' -Name EditionID
            if($edition -match '^(Core|Starter)'){throw "Редакция $edition не поддерживает RSAT."}
            $state=Get-WindowsCapability -Online -Name $name
            if(!$state){throw "Компонент AD DS недоступен для $($os.Caption)"}
            $installed=$state.State -eq 'Installed'
        }
        [pscustomobject]@{Server=$server;Installed=$installed;Version=$os.Version;OS=$os.Caption;Arch=$env:PROCESSOR_ARCHITECTURE;Console=(Test-Path "$env:SystemRoot\System32\dsa.msc")}
    } @($cap)
    Write-Stage "$($info.OS) $($info.Version) $($info.Arch)"
    if($info.Installed -and $info.Console){Write-Stage 'Компонент уже установлен, dsa.msc найдена';$code=0}
    else{
        if($Source){
            if($info.Server){throw 'Для Windows Server отключите клиентский источник FoD.'}
            $pattern="Microsoft-Windows-ActiveDirectory-DS-LDS-Tools-FoD-Package~*~$($info.Arch)~*.cab"
            if(!(Get-ChildItem -LiteralPath $Source -File -Filter $pattern)){throw "Нет AD DS FoD для $($info.Arch). Проверьте официальный источник Microsoft."}
            Write-Stage 'Проверка подписей пакетов Microsoft'
            foreach($package in Get-ChildItem -LiteralPath $Source -File -Force -Recurse){
                if($package.Extension -notin '.cab','.cat','.xml','.txt','.ini'){throw "Недопустимый файл в репозитории: $($package.Name)"}
                if($package.Extension -notin '.cab','.cat'){continue}
                $signature=Get-AuthenticodeSignature -LiteralPath $package.FullName
                if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '(^|,\s*)O=Microsoft Corporation(,|$)'){
                    throw "Не подтверждена подпись Microsoft: $($package.Name). Используйте проверенный источник Windows."
                }
            }
            if($session){
                Write-Stage 'Копирование репозитория через сеанс WinRM'
                $stage=Invoke-TargetStep {
                    $path=Join-Path $env:TEMP ('ADManager-FoD-'+[guid]::NewGuid().ToString('N'))
                    (New-Item -ItemType Directory -Path $path -ErrorAction Stop).FullName
                }
                foreach($item in Get-ChildItem -LiteralPath $Source -Force){
                    Copy-Item -LiteralPath $item.FullName -ToSession $session -Destination $stage -Recurse -ErrorAction Stop
                }
                $Source=$stage
            }
        }
        Write-Stage 'Проверка применимости и установка штатными средствами Windows'
        $result=Invoke-TargetStep {
            param($name,$server,$folder)
            $ErrorActionPreference='Stop'
            if($server){
                $r=Install-WindowsFeature -Name RSAT-AD-Tools -IncludeAllSubFeature -IncludeManagementTools
                $restart=$r.RestartNeeded -eq 'Yes'
                $ok=(Get-WindowsFeature -Name RSAT-AD-Tools).Installed
            }else{
                $options=@{Online=$true;Name=$name}
                if($folder){$options.Source=$folder;$options.LimitAccess=$true}
                $r=Add-WindowsCapability @options
                $restart=$r.RestartNeeded
                $ok=(Get-WindowsCapability -Online -Name $name).State -eq 'Installed'
            }
            if($restart){return 'Требуется перезагрузка. После неё проверьте dsa.msc.'}
            if(!$ok -or !(Test-Path "$env:SystemRoot\System32\dsa.msc")){throw 'Windows не подтвердила наличие компонента и dsa.msc. Проверьте DISM.log.'}
            'Компонент установлен, dsa.msc найдена'
        } @($cap,$info.Server,$Source)
        Write-Stage "$result"
        $code=0
    }
}catch{Write-Stage "Ошибка на $Target. $($_.Exception.Message)"}
finally{
    if($session){
        if($stage){
            try{
                Invoke-TargetStep {
                    param($folder)
                    $full=[IO.Path]::GetFullPath($folder)
                    if([IO.Path]::GetDirectoryName($full) -ne [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') -or
                       [IO.Path]::GetFileName($full) -notmatch '^ADManager-FoD-[a-f0-9]{32}$'){throw 'Неверная папка очистки'}
                    Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction Stop
                } @($stage)
            }catch{Write-Stage "Не удалось очистить $stage. $($_.Exception.Message)"}
        }
        Remove-PSSession -Session $session
    }
}
exit $code
