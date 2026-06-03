#Requires -Version 5.1
<#
.SYNOPSIS
  Installs Unity ML-Agents on Windows using Python 3.10.11 in an isolated virtual environment.

.IMPORTANT
  Unity ML-Agents 1.1.0 officially supports Python >=3.10.1 and <=3.10.12.
  This script requires Python 3.10.11 x64 by default.

.USAGE
  PowerShell:
    Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
    .\Install-UnityMLAgents-Python31011.ps1

  CPU-only:
    .\Install-UnityMLAgents-Python31011.ps1 -Torch cpu

  CUDA:
    .\Install-UnityMLAgents-Python31011.ps1 -Torch cuda

  Allow another compatible Python 3.10 patch version:
    .\Install-UnityMLAgents-Python31011.ps1 -AllowAnySupported310
#>

[CmdletBinding()]
param(
    [string]$VenvPath = ".\.venv-mlagents-py31011",

    # cuda = PyTorch CUDA 12.1, cpu = PyTorch CPU-only, skip = do not install torch separately
    [ValidateSet("cuda", "cpu", "skip")]
    [string]$Torch = "cuda",

    # pypi = mlagents==1.1.0 from PyPI, repo = local/release_23 Unity-Technologies/ml-agents repo
    [ValidateSet("pypi", "repo")]
    [string]$Source = "pypi",

    [string]$RepoPath = ".\ml-agents",

    [switch]$CloneRepo,

    # Allows Python 3.10.1 - 3.10.12 instead of exactly 3.10.11.
    [switch]$AllowAnySupported310
)

$ErrorActionPreference = "Stop"

function Write-Step {
    param([string]$Message)
    Write-Host ""
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Run {
    param(
        [Parameter(Mandatory=$true, Position=0)]
        [string]$File,

        [Parameter(Position=1, ValueFromRemainingArguments=$true)]
        [string[]]$ArgumentList
    )

    Write-Host ">> $File $($ArgumentList -join ' ')" -ForegroundColor DarkGray
    & $File @ArgumentList
    if ($LASTEXITCODE -ne 0) {
        throw "Command failed: $File $($ArgumentList -join ' ')"
    }
}

function Get-Python31011 {
    $candidates = @()

    $pyLauncher = Get-Command py -ErrorAction SilentlyContinue
    if ($pyLauncher) {
        try {
            $candidate = (& py -3.10 -c "import sys; print(sys.executable)" 2>$null)
            if ($LASTEXITCODE -eq 0 -and $candidate) {
                $candidates += $candidate.Trim()
            }
        } catch {}
    }

    $pythonCmd = Get-Command python -ErrorAction SilentlyContinue
    if ($pythonCmd) {
        try {
            $candidate = (& python -c "import sys; print(sys.executable)" 2>$null)
            if ($LASTEXITCODE -eq 0 -and $candidate) {
                $candidates += $candidate.Trim()
            }
        } catch {}
    }

    $PythonCheckCode = @'
import os
import platform
import sys

v = sys.version_info
is_64 = platform.architecture()[0] == "64bit"
allow_any = os.environ.get("ALLOW_ANY_SUPPORTED_310") == "1"

exact_ok = (v.major, v.minor, v.micro) == (3, 10, 11)
range_ok = (v.major, v.minor) == (3, 10) and 1 <= v.micro <= 12

ok = is_64 and (exact_ok or (allow_any and range_ok))

print("{} | Python {} | {}".format(
    sys.executable,
    sys.version.split()[0],
    platform.architecture()[0]
))

raise SystemExit(0 if ok else 1)
'@

    foreach ($candidate in ($candidates | Select-Object -Unique)) {
        if ($AllowAnySupported310) {
            $env:ALLOW_ANY_SUPPORTED_310 = "1"
        } else {
            Remove-Item Env:\ALLOW_ANY_SUPPORTED_310 -ErrorAction SilentlyContinue
        }

        & $candidate -c $PythonCheckCode
        if ($LASTEXITCODE -eq 0) {
            Remove-Item Env:\ALLOW_ANY_SUPPORTED_310 -ErrorAction SilentlyContinue
            return $candidate
        }
    }

    Remove-Item Env:\ALLOW_ANY_SUPPORTED_310 -ErrorAction SilentlyContinue

    if ($AllowAnySupported310) {
        throw @"
No compatible Python 3.10 x64 was found.

Install Python 3.10.11 x86-64 for Windows:
  https://www.python.org/downloads/release/python-31011/

Or install any supported Python 3.10 version in range 3.10.1 - 3.10.12.
In the installer, enable:
  [x] Add python.exe to PATH
"@
    }

    throw @"
Python 3.10.11 x64 was not found.

Install Python 3.10.11 x86-64 for Windows:
  https://www.python.org/downloads/release/python-31011/

In the installer, enable:
  [x] Add python.exe to PATH

If you intentionally want to use another supported 3.10 version, run:
  .\Install-UnityMLAgents-Python31011.ps1 -AllowAnySupported310
"@
}

Write-Step "Checking Python 3.10.11"
$BasePython = Get-Python31011
Write-Host "Using: $BasePython" -ForegroundColor Green

Write-Step "Creating virtual environment: $VenvPath"
if (-not (Test-Path $VenvPath)) {
    Run $BasePython "-m" "venv" $VenvPath
} else {
    Write-Host "Virtual environment already exists. Skipping creation." -ForegroundColor Yellow
}

$VenvPython = Join-Path $VenvPath "Scripts\python.exe"

Write-Step "Upgrading pip, setuptools and wheel"
Run $VenvPython "-m" "pip" "install" "--upgrade" "pip" "setuptools" "wheel"

Write-Step "Environment info"
Run $VenvPython "--version"
Run $VenvPython "-m" "pip" "--version"

if ($Torch -eq "cuda") {
    Write-Step "Installing PyTorch CUDA 12.1: torch~=2.2.1"
    Run $VenvPython "-m" "pip" "install" "torch~=2.2.1" "--index-url" "https://download.pytorch.org/whl/cu121"
} elseif ($Torch -eq "cpu") {
    Write-Step "Installing PyTorch CPU-only: torch~=2.2.1"
    Run $VenvPython "-m" "pip" "install" "torch~=2.2.1" "--index-url" "https://download.pytorch.org/whl/cpu"
} else {
    Write-Step "Skipping separate PyTorch installation"
}

if ($Source -eq "pypi") {
    Write-Step "Installing Unity ML-Agents from PyPI: mlagents==1.1.0"
    Run $VenvPython "-m" "pip" "install" "mlagents==1.1.0"
} else {
    Write-Step "Installing Unity ML-Agents from release_23 repository"

    if ($CloneRepo -and -not (Test-Path $RepoPath)) {
        $git = Get-Command git -ErrorAction SilentlyContinue
        if (-not $git) {
            throw "Git was not found. Install Git for Windows or use -Source pypi."
        }
        Run "git" "clone" "--branch" "release_23" "https://github.com/Unity-Technologies/ml-agents.git" $RepoPath
    }

    if (-not (Test-Path $RepoPath)) {
        throw "Repository path not found: $RepoPath. Provide -RepoPath or run with -CloneRepo."
    }

    Run $VenvPython "-m" "pip" "install" (Join-Path $RepoPath "ml-agents-envs")
    Run $VenvPython "-m" "pip" "install" (Join-Path $RepoPath "ml-agents")
}

Write-Step "Checking dependency conflicts: pip check"
Run $VenvPython "-m" "pip" "check"

Write-Step "Versions of key packages"
$VersionCheckCode = @'
import importlib.metadata as md
import sys

packages = [
    "mlagents",
    "mlagents_envs",
    "torch",
    "numpy",
    "protobuf",
    "grpcio",
    "h5py",
    "Pillow",
    "PyYAML",
    "tensorboard",
    "six",
    "cattrs",
    "attrs",
    "huggingface_hub",
    "pypiwin32",
    "pywin32",
    "onnx",
    "cloudpickle",
    "gym",
    "pettingzoo",
    "filelock",
]

print("Python: {}".format(sys.version.split()[0]))
print("-" * 46)
for name in packages:
    try:
        print("{:<18} {}".format(name, md.version(name)))
    except md.PackageNotFoundError:
        print("{:<18} NOT INSTALLED".format(name))
'@

Run $VenvPython "-c" $VersionCheckCode

Write-Step "Testing mlagents-learn command"
$MlagentsLearn = Join-Path $VenvPath "Scripts\mlagents-learn.exe"
if (Test-Path $MlagentsLearn) {
    & $MlagentsLearn "--help" | Select-Object -First 20
    if ($LASTEXITCODE -ne 0) {
        throw "mlagents-learn --help failed."
    }
} else {
    Run $VenvPython "-m" "mlagents.trainers.learn" "--help"
}

Write-Host ""
Write-Host "Done." -ForegroundColor Green
Write-Host "Activate the environment:"
Write-Host "  $VenvPath\Scripts\Activate.ps1"
Write-Host "Check command:"
Write-Host "  mlagents-learn --help"
