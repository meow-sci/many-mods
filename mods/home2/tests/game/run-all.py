"""Runs HOME2's scenarios, each in a game started for it alone, and prints one line per scenario.

    python mods/home2/tests/game/run-all.py                 all of them
    python mods/home2/tests/game/run-all.py balls fly-in    only these
    python mods/home2/tests/game/run-all.py --times 6 balls every one six times
    python mods/home2/tests/game/run-all.py --no-rovers     without the ones that need Out of Alignment Rovers

Build first (dotnet build ManyMods.slnx -c Release): this deploys what is in artifacts/stage. A game already running on this PC takes
time from the solver and spoils the time warp figures, so the script does not start beside one (--anyway does).
The exit code is the number of runs that did not pass, 100 at most.
"""
import argparse, json, os, subprocess, sys, time
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
WINDOWS = os.name == 'nt'
AGENT = ['cmd', '/c', r'harness\ksa-agent.cmd'] if WINDOWS else ['harness/ksa-agent']


def agent(mods, instance, *words, timeout=900):
    run = subprocess.run([*AGENT, '--mod', mods, '--instance', instance, '--quiet', *words], cwd=ROOT, capture_output=True, text=True,
                         encoding='utf-8', errors='replace', timeout=timeout)
    try:
        return json.loads(run.stdout)
    except ValueError:
        return {'ok': False, 'error': {'code': 'no_answer', 'message': (run.stdout + run.stderr)[-300:]}}


def running_games():
    if WINDOWS:
        listing = subprocess.run(['tasklist', '/fo', 'csv', '/nh'], capture_output=True, text=True).stdout.lower()
        return sum(line.startswith(('"starmap.exe"', '"ksa.exe"')) for line in listing.splitlines())
    return subprocess.run(['pgrep', '-c', '-f', 'StarMap.dll|KSA.dll'], capture_output=True, text=True).stdout.strip() not in ('', '0')


def main():
    options = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    options.add_argument('names', nargs='*')
    options.add_argument('--times', type=int, default=1)
    options.add_argument('--mod', help='mods to load, instead of the ones the scenario needs')
    options.add_argument('--instance', default='home2all')
    options.add_argument('--no-rovers', action='store_true')
    options.add_argument('--anyway', action='store_true')
    options.add_argument('--logs', action='store_true', help="print the scenarios' own log lines too")
    chosen = options.parse_args()
    names = chosen.names or sorted(p.stem for p in (HERE / 'scenarios').glob('*.json'))
    if running_games() and not chosen.anyway:
        sys.exit('A game is already running on this PC; --anyway starts beside it.')

    bad, deployed, started = 0, None, time.time()
    for name in names:
        rover = name.startswith('rover-')
        mods = chosen.mod or ('home2,ooo-rovers' if rover else 'home2')
        for turn in range(chosen.times):
            label = f'{name} #{turn + 1}' if chosen.times > 1 else name
            if rover and chosen.no_rovers:
                print(f'skipped  {label:26}', flush=True)
                continue
            begin = time.time()
            agent(mods, chosen.instance, 'stop')
            # launch does not deploy by itself, and a second set of mods needs the first one's switched off.
            up = agent(mods, chosen.instance, 'launch', *(['--deploy'] if deployed != mods else []))
            deployed = mods
            if not up.get('ok'):
                bad += 1
                print(f'NO GAME  {label:26} {up.get("error")}', flush=True)
                continue
            answer = agent(mods, chosen.instance, 'run', name)
            result = answer.get('result') if isinstance(answer.get('result'), dict) else answer
            report = Path(result['report']) if result.get('report') else None
            full = json.loads(report.read_text(encoding='utf-8')) if report and report.exists() else result
            passed = bool(full.get('ok'))
            bad += not passed
            optional = [s for s in full.get('steps', []) if s.get('status') == 'failed' and s.get('optional')]
            print(f'{"passed" if passed else "FAILED":8} {label:26} {full.get("seconds", 0):5.0f} s'
                  f' ({time.time() - begin:.0f} s with the start), {full.get("passed", 0)} steps, {full.get("skipped", 0)} skipped,'
                  f' {len(optional)} optional failed', flush=True)
            for step in full.get('steps', []):
                if step.get('status') == 'failed':
                    print(f'           {"optional " if step.get("optional") else ""}step {step["index"]}: {str(step.get("message"))[:200]}', flush=True)
                elif chosen.logs and step.get('type') == 'log':
                    print(f'           {step.get("text") or step.get("message")}', flush=True)
            if not full.get('steps'):
                print(f'           {answer.get("error")}', flush=True)
            if report:
                print(f'           {report.parent}', flush=True)
    agent('home2', chosen.instance, 'stop')
    print(f'{bad} did not pass; {(time.time() - started) / 60:.0f} minutes', flush=True)
    sys.exit(min(bad, 100))


main()
