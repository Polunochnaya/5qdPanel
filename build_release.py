"""Compile the two production GUI assemblies and publish a single installer."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'installer'))
from build import build_package, check_exe

ASSETS = ROOT / 'installer/assets'
DESKTOP = ROOT / 'desktop'
WIZARD = ROOT / 'installer/wizard'
APP_REFS = ('mscorlib', 'System', 'System.Core', 'System.Xml', 'System.Xaml',
            'Microsoft.CSharp', 'System.Windows.Forms', 'System.Drawing',
            'System.Web.Extensions', 'PresentationCore', 'PresentationFramework', 'WindowsBase')
SETUP_REFS = APP_REFS + ('System.IO.Compression',)
DESKTOP_RES = {'pattern-mask.png': ASSETS/'pattern-mask.png', 'Style.xaml': DESKTOP/'Style.xaml', 'logo.png': ASSETS/'logo.png', 'wordmarks.xaml': ASSETS/'wordmarks.xaml', 'logo.ico': ASSETS/'logo.ico'}
SETUP_RES = {'window.xaml': WIZARD/'window.xaml', **{k: DESKTOP_RES[k] for k in ('logo.png', 'logo.ico', 'wordmarks.xaml')}}


def compiler():
    explicit = os.environ.get('PANEL_CSC')
    if explicit and Path(explicit).is_file():
        binary = Path(explicit)
        if binary.suffix.lower() == '.dll':
            if not shutil.which('dotnet'):
                raise RuntimeError('Roslyn csc.dll requires dotnet on the build host.')
            return [shutil.which('dotnet'), str(binary)]
        return [str(binary)]
    if os.name == 'nt':
        binary = Path(os.environ['SystemRoot'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        if binary.is_file():
            return [str(binary)]
    dotnet = shutil.which('dotnet')
    if dotnet:
        sdks = subprocess.check_output([dotnet, '--list-sdks'], text=True).splitlines()
        for row in reversed(sdks):
            version, sep, folder = row.partition(' [')
            if sep:
                binary = Path(folder.rstrip(']'))/version/'Roslyn/bincore/csc.dll'
                if binary.is_file():
                    return [dotnet, str(binary)]
    raise RuntimeError('C# compiler unavailable: no Framework64 csc.exe or .NET SDK Roslyn compiler.')


def reference_dir():
    candidates = []
    explicit = os.environ.get('PANEL_NET48_REFERENCES')
    if explicit:
        candidates.append(Path(explicit))
    for key in ('ProgramFiles(x86)', 'ProgramFiles'):
        if os.environ.get(key):
            candidates.append(Path(os.environ[key])/'Reference Assemblies/Microsoft/Framework/.NETFramework/v4.8')
    packages = Path(os.environ.get('NUGET_PACKAGES') or Path.home()/'.nuget/packages')
    candidates.extend(packages.glob('microsoft.netframework.referenceassemblies.net48/*/build/.NETFramework/v4.8'))
    for directory in candidates:
        if all((directory/(name+'.dll')).is_file() for name in SETUP_REFS):
            return directory.resolve()
    raise RuntimeError('The .NET Framework 4.8 reference assembly pack (including WPF) is unavailable.')


def compile_gui(csc, refs_dir, output, folder, references, resources, behavior_test=False):
    if len(references) != len({name.casefold() for name in references}):
        raise ValueError('Duplicate assembly reference')
    sources = sorted(folder.glob('*.cs')) + sorted((ROOT/'installer/native').glob('*.cs'))
    if not sources:
        raise ValueError(str(folder))
    # No automatic csc.rsp and no implicit mscorlib. Every reference comes from
    # one targeting pack, including on machines that have multiple GAC versions.
    args = [*csc, '/nologo', '/noconfig', '/nostdlib+', '/target:winexe', '/platform:x64',
            '/optimize+', '/utf8output', '/codepage:65001', '/out:'+str(output),
            '/win32icon:'+str(ASSETS/'logo.ico'),
            '/win32manifest:'+str(ROOT/'installer/native/app.manifest')]
    if csc[-1].endswith('csc.dll'):
        args.extend(['/deterministic+', '/pathmap:'+str(ROOT)+'=/_/src'])
    args.extend('/reference:'+str(refs_dir/(name+'.dll')) for name in references)
    args.extend('/resource:'+str(file)+','+name for name, file in resources.items())
    if behavior_test:
        sources.append(ROOT/'tests/Behavior.cs')
        args.extend(['/target:exe', '/main:PanelDesktop.Behavior'])
    subprocess.run(args + list(map(str, sources)), check=True)
    check_exe(output)


def release(out):
    errors = []
    try:
        csc = compiler()
    except RuntimeError as err:
        errors.append(str(err))
    try:
        references = reference_dir()
    except RuntimeError as err:
        errors.append(str(err))
    if errors:
        raise RuntimeError(' '.join(errors))
    out.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=out) as location:
        temp = Path(location)
        appdir = temp/'publish'
        appdir.mkdir()
        app = appdir/'5qdPanel.exe'
        compile_gui(csc, references, app, DESKTOP, APP_REFS, DESKTOP_RES)
        package = temp/'application.zip'
        build_package(appdir, DESKTOP/'product.json', package)
        with zipfile.ZipFile(package) as archive:
            spec = json.loads(archive.read('product.json'))
            content = archive.read('app/'+spec['entry'])
            if content != app.read_bytes() or hashlib.sha256(content).hexdigest() != spec['files'][0]['sha256']:
                raise ValueError('Embedded application bytes differ from compiler output')
        setup = temp/'5qdPanel.setup.exe'
        compile_gui(csc, references, setup, WIZARD, SETUP_REFS,
                    dict(SETUP_RES, **{'5qdPanel.Payload.zip': package}))
        sys.path.insert(0,str(ROOT/'tests'))
        from verify_release import verify
        verify(setup)
        if os.name == 'nt':
            test = temp/'Behavior.exe'
            compile_gui(csc, references, test, DESKTOP, APP_REFS, DESKTOP_RES, behavior_test=True)
            subprocess.run([str(test)], check=True, timeout=60)
            subprocess.run([str(app), '--verify-install'], check=True, timeout=60)
            subprocess.run([str(setup), '--verify-build'], check=True, timeout=60)
        os.replace(setup, out/'5qdPanel.setup.exe')
    return out/'5qdPanel.setup.exe'


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('out', nargs='?', type=Path, default=ROOT/'dist')
    args = parser.parse_args()
    try:
        print(release(args.out.resolve()))
    except (RuntimeError, ValueError, OSError, subprocess.SubprocessError) as error:
        parser.exit(1, 'Release was not built. '+str(error)+'\n')
