#Requires -Version 5.1
<#
.SYNOPSIS
  Installs Unity ML-Agents on Windows using a forced Python 3.10.11 path if provided.

.WHY THIS VERSION EXISTS
  If a virtual environment already exists, it keeps using the Python version that created it.
  This script adds:
    -PythonPath     to force a specific python.exe
    -RecreateVenv   to delete and recreate the virtual environment

.EXAMPLES
  1) First list installed Python versions:
       py -0p

  2) Run with an explicit Python 3.10.11 path:
       .\Install-UnityMLAgents-Python31011-FORCED.ps1 -PythonPath "C:\Users\aniak\AppData\Local\Programs\Python\Python310\python.exe" -RecreateVenv

  3) CPU-only:
       .\Install-UnityMLAgents-Python31011-FORCED.ps1 -PythonPath "C:\Path\To\Python310\python.exe" -RecreateVenv -Torch cpu
#>

[CmdletBinding()]
param(
    [string]$VenvPath = ".\.venv-mlagents-py31011",

    # Full path to Python 3.10.11 python.exe.
    # Example: C:\Users\aniak\AppData\Local\Programs\Python\Python310\python.exe
    [string]$PythonPath = "C:\Users\aniak\AppData\Local\Programs\Python\Python310\python.exe",

    # Delete the existing venv before creating it. Use this if the old venv used the wrong Python.
    [switch]$RecreateVenv,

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

function Test-PythonVersion {
    param([Parameter(Mandatory=$true)][string]$Candidate)

    if (-not (Test-Path $Candidate)) {
        return $false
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

    if ($AllowAnySupported310) {
        $env:ALLOW_ANY_SUPPORTED_310 = "1"
    } else {
        Remove-Item Env:\ALLOW_ANY_SUPPORTED_310 -ErrorAction SilentlyContinue
    }

    & $Candidate -c $PythonCheckCode
    $result = $LASTEXITCODE
    Remove-Item Env:\ALLOW_ANY_SUPPORTED_310 -ErrorAction SilentlyContinue
    return ($result -eq 0)
}

function Get-Python31011 {
    if ($PythonPath -and $PythonPath.Trim() -ne "") {
        Write-Step "Checking explicit PythonPath"
        if (Test-PythonVersion -Candidate $PythonPath) {
            return $PythonPath
        }

        throw @"
The provided -PythonPath is not Python 3.10.11 x64, or it does not exist:

  $PythonPath

Check installed Python paths with:
  py -0p

Then run again, for example:
  .\Install-UnityMLAgents-Python31011-FORCED.ps1 -PythonPath "C:\Users\aniak\AppData\Local\Programs\Python\Python310\python.exe" -RecreateVenv
"@
    }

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

    foreach ($candidate in ($candidates | Select-Object -Unique)) {
        if (Test-PythonVersion -Candidate $candidate) {
            return $candidate
        }
    }

    throw @"
Python 3.10.11 x64 was not found automatically.

Run:
  py -0p

Then copy the path to Python 3.10.11 and run:
  .\Install-UnityMLAgents-Python31011-FORCED.ps1 -PythonPath "FULL_PATH_TO_PYTHON_3_10_11\python.exe" -RecreateVenv

Example:
  .\Install-UnityMLAgents-Python31011-FORCED.ps1 -PythonPath "C:\Users\aniak\AppData\Local\Programs\Python\Python310\python.exe" -RecreateVenv
"@
}

Write-Step "Selecting Python 3.10.11"
$BasePython = Get-Python31011
Write-Host "Selected base Python: $BasePython" -ForegroundColor Green

if ((Test-Path $VenvPath) -and $RecreateVenv) {
    Write-Step "Removing existing virtual environment: $VenvPath"
    Remove-Item -Recurse -Force $VenvPath
}

Write-Step "Creating virtual environment: $VenvPath"
if (-not (Test-Path $VenvPath)) {
    Run $BasePython "-m" "venv" $VenvPath
} else {
    Write-Host "Virtual environment already exists. Skipping creation." -ForegroundColor Yellow
    Write-Host "If it uses the wrong Python, rerun with -RecreateVenv." -ForegroundColor Yellow
}

$VenvPython = Join-Path $VenvPath "Scripts\python.exe"

Write-Step "Verifying virtual environment Python"
Run $VenvPython "-c" "import sys, platform; print(sys.executable); print(sys.version); print(platform.architecture()[0])"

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
Write-Host "Selected base Python:"
Write-Host "  $BasePython"
Write-Host "Virtual environment Python:"
Write-Host "  $VenvPython"
Write-Host "Activate the environment:"
Write-Host "  $VenvPath\Scripts\Activate.ps1"
Write-Host "Check command:"
Write-Host "  mlagents-learn --help"
