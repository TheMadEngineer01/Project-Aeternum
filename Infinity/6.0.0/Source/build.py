"""Build the Watcher gameplay hosts against external game and loader references."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tempfile

SOURCE = Path(__file__).resolve().parent


def compile_host(msbuild, game, refs, directory, umm=False):
    shutil.copytree(SOURCE / 'Watcher', directory)
    if umm:
        shutil.copytree(SOURCE / 'UMM', directory, dirs_exist_ok=True)
    # Both prepared projects retain the historical BepInEx configuration name.
    subprocess.run([msbuild, directory / 'Bootstrap/NewIEMod.csproj', '/t:Rebuild',
                    '/p:Configuration=Release', '/p:NewIEModLoader=BepInEx', '/p:GameRoot=' + str(game),
                    '/p:BepInExCorePath=' + str(refs), '/p:UseSharedCompilation=false',
                    '/nologo', '/verbosity:minimal', '/nodeReuse:false'], check=True)
    return directory / 'artifacts/BepInEx/Release'


def copy_payload(artifacts, destination):
    destination.mkdir(parents=True)
    for filename in ('NewIEMod.dll', 'NewIEMod.Core.dll'):
        shutil.copyfile(artifacts / filename, destination / filename)
    for filename in ('LICENSE', 'ATTRIBUTION.md'):
        shutil.copyfile(SOURCE / filename, destination / filename)
    for folder in ('Data', 'Localization'):
        shutil.copytree(SOURCE / 'Watcher' / folder, destination / folder)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('game', 'bepinex', 'manager', 'msbuild', 'output'):
        parser.add_argument('--' + name, type=Path, required=True)
    parser.add_argument('--verify', action='store_true', help='Require every output to match the original digest.')
    args = parser.parse_args()
    game = args.game.resolve(strict=True)
    managed = game / 'PillarsOfEternity_Data/Managed'
    bep = args.bepinex.resolve(strict=True)
    manager = args.manager.resolve(strict=True)
    msbuild = args.msbuild.resolve(strict=True)
    output = args.output.resolve()
    if game in output.parents or output == game or output == SOURCE or (SOURCE / 'Watcher') in output.parents:
        raise ValueError('Select a new output folder outside the game and build inputs.')
    for dependency in (managed / 'Assembly-CSharp.dll', bep / 'BepInEx.dll', bep / '0Harmony.dll', bep / 'Mono.Cecil.dll',
                       manager / 'UnityModManager.dll', manager / '0Harmony.dll', manager / 'dnlib.dll'):
        if not dependency.is_file():
            raise FileNotFoundError(dependency)
    output.mkdir(parents=True)
    with tempfile.TemporaryDirectory(dir=output) as temp:
        host = compile_host(msbuild, game, bep, Path(temp) / 'next')
        plugin = Path('BepInEx/plugins/NewIEMod.Diagnostics')
        copy_payload(host, output / 'BepInEx' / plugin)
        copy_payload(host, output / 'Coexistence' / plugin)
        standalone = compile_host(msbuild, game, manager, Path(temp) / 'umm', umm=True)
        mod = output / 'UMM/Mods/InfinityWatcher'
        copy_payload(standalone, mod)
        shutil.copyfile(SOURCE / 'UMM/Info.json', mod / 'Info.json')
        starter = output / 'Coexistence/BepInEx/plugins/InfinityWatcher.Manager.dll'
        refs = [bep / 'BepInEx.dll', host / 'NewIEMod.Core.dll', managed / 'UnityEngine.dll',
                managed / 'UnityEngine.CoreModule.dll', managed / 'netstandard.dll']
        subprocess.run([msbuild.parent / 'Roslyn/csc.exe', '/target:library', '/nologo', '/optimize+',
                        '/deterministic+', '/warnaserror+', '/out:' + str(starter),
                        *['/r:' + str(item) for item in refs if item.is_file()], SOURCE / 'Coexistence/ManagerStarter.cs'],
                        check=True)
    if args.verify:
        expected = json.loads((SOURCE / 'ReferenceHashes.json').read_bytes())
        actual = {p.relative_to(output).as_posix():hashlib.sha256(p.read_bytes()).hexdigest()
                  for p in output.rglob('*') if p.is_file()}
        if actual != expected:
            changed = sorted(name for name in actual.keys() | expected.keys() if actual.get(name) != expected.get(name))
            raise RuntimeError('Output differences: ' + ', '.join(changed))
        print('All', len(actual), 'outputs match the recorded SHA-256 values.')
    print('Built Watcher game files in', output)


if __name__ == '__main__':
    main()
