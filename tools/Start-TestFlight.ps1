# User-invoked Windows quick flight. Normal Steam launches retain normal sound.
param([string]$Game = (Join-Path $PSScriptRoot '..\..\..'))
$ErrorActionPreference='Stop'
$exe=(Get-Item -LiteralPath (Join-Path $Game 'NuclearOption.exe')).FullName
if(Get-Process -Name NuclearOption -ErrorAction SilentlyContinue){throw 'Close the current session before starting another test flight.'}
if(!(Test-Path -LiteralPath "$PSScriptRoot\Flightview.dll")){throw 'Run the installed copy beside the Flightview plugin.'}
# This is an interactive test flight, started only by the user.
Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -ArgumentList @('-disableaudio','-flightview-test-flight')
