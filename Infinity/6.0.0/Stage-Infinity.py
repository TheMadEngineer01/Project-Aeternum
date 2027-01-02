"""Infinity Toolkit 6.0.0. Offline staging only. Python 3.10+ standard library."""
import argparse, csv, hashlib, io, json, shutil, tempfile, zipfile
from pathlib import Path
PINS = {'Infinity-Toolkit-6.0.0-Pillars-of-Eternity.zip': [8222743, '53a04c8fd8d3ac4700d5b0fb5cf5441ed8255ce5fd1b4f93145cb69c86d62f0a'], 'Infinity-Toolkit-6.0.0-Deadfire.zip': [9068835, 'a0818bf5017a6da5bbbdf7d3e73669bab435f6b3bf3eb92be20db073ca675a03'], 'Infinity-Toolkit-6.0.0-Tyranny.zip': [14989275, 'da3ffdc06d7599e13d7be7004fd57102fb310e593bb467572110045cf6ef48a9'], 'Infinity-Toolkit-6.0.0-Torment.zip': [439021, '913fb1f81a681580838ed489631db7c465b0b6f9cbebdf4b7057e2d0bb6be251']}
def check(ok,message):
    if not ok:raise ValueError(message)
def sha(data):return hashlib.sha256(data).hexdigest()
def digest(f):
    h=hashlib.sha256()
    with f.open('rb') as stream:
        for buf in iter(lambda:stream.read(1048576),b''):h.update(buf)
    return h.hexdigest()
def reference(folder,profiles):
    names={p['exe'] for p in profiles}
    if 'Tyranny.exe' in names and not (folder/'Tyranny.exe').is_file():names.add('Tyranny64.exe')
    found=[f/exe for f in [folder,folder/'WIN'] for exe in names if (f/exe).is_file()]
    check(len(found)==1,'Select one game root, or the Torment WIN folder.')
    player=found[0]
    code=player.parent/profiles[0]['managed']
    pair=digest(code),digest(code.with_name('Assembly-CSharp-firstpass.dll'))
    matches=[p for p in profiles if pair==(p['managedHash'],p['firstpassHash'])]
    check(matches,'No matching managed build. Leave this installation unchanged.')
    h=digest(player)
    exact=[p for p in profiles if p['exeHash']==h and p['exe']==player.name]
    if exact:
        check(exact[0] in matches,'Mixed game build.')
        if exact[0].get('player64'):
            check(digest(player.parent/'Tyranny64.exe')==exact[0]['player64'],'Unexpected Tyranny64.exe.')
        return exact[0]['store']+' '+exact[0]['version']+' reference files matched.'
    with player.open('rb') as f:
        check(f.read(2)==b'MZ','Unknown Windows executable.')
        f.seek(60)
        offset=int.from_bytes(f.read(4),'little')
        f.seek(offset)
        check(f.read(6)==b'PE\x00\x00\x64\x86','Windows x64 required.')
    return 'Local x64 player, matching managed reference '+matches[0]['version']+'. Store integration unverified.'
def stage(archive,mode,dest,first=None,game_root=None):
    check(not dest.exists() and not dest.is_symlink() and dest.parent.is_dir(),'Choose a new directory with an existing parent.')
    check(archive.name in PINS,'Use the exact distribution filename.')
    check(archive.stat().st_size==PINS[archive.name][0],'Unexpected download size.')
    data=archive.read_bytes()
    check(sha(data)==PINS[archive.name][1],'Checksum mismatch. Obtain the original release ZIP.')
    with zipfile.ZipFile(io.BytesIO(data)) as z:
        profiles=json.loads(z.read('Builds.json'))
        if game_root:
            print(reference(game_root,profiles))
            check(not dest.resolve().is_relative_to(game_root.resolve()),'Choose a staging path outside the game.')
        check(first is None or profiles[0]['game']=='Tsunami','First playthrough is for Torment only.')
        check(first is not None or profiles[0]['game']!='Tsunami','Select --first for a new Torment profile or --standard for the original expanded defaults.')
        rows=csv.DictReader(io.StringIO(z.read('Install.tsv').decode('utf8')),delimiter='\t')
        files={}
        for r in rows:
            if r['Layout']!=mode or r['Preset'] not in ('All','First' if first else 'Standard'):continue
            name=r['Destination']
            check(name and all(x not in ('','.','..') and ':' not in x and '\\' not in x for x in name.split('/')),'Invalid relative destination.')
            check(name.casefold() not in files,'Repeated destination.')
            b=z.read(r['File'])
            check(sha(b)==r['SHA256'],'Invalid payload.')
            files[name.casefold()]=(name,b)
        check(files,'Unknown layout.')
        with tempfile.TemporaryDirectory(dir=dest.parent) as temp:
            new=Path(temp)/'payload'
            for n,b in sorted(files.values(),key=lambda t:t[0].endswith('.enabled')):
                f=new/n
                f.parent.mkdir(parents=True,exist_ok=True)
                f.write_bytes(b)
                check(digest(f)==sha(b),'Output verification failed.')
            check(not dest.exists() and not dest.is_symlink(),'Destination already in use.')
            new.rename(dest)
        print('Verified',len(files),'files for',mode,'in',dest)
        print('Staging only. Read START-HERE.md in the download before copying anything. Supply loaders separately.')
if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('archive',type=Path)
    p.add_argument('layout',choices=['BepInEx','UMM','Coexistence'])
    p.add_argument('output',type=Path,help='new folder outside the game')
    preset=p.add_mutually_exclusive_group()
    preset.add_argument('--first',dest='first',action='store_true',help='Torment fresh profile only')
    preset.add_argument('--standard',dest='first',action='store_false',help='Torment expanded defaults including local diagnostics')
    p.set_defaults(first=None)
    p.add_argument('--game-root',type=Path,help='optional read-only game fingerprint comparison')
    a=p.parse_args()
    try:stage(a.archive,a.layout,a.output,a.first,a.game_root)
    except (ValueError,OSError,zipfile.BadZipFile,KeyError) as e:p.error(str(e))

