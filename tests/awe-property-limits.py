"""Extra employees per property: each property's capacity is its own limit plus the player's bonus.

    python -I tests/awe-property-limits.py <slot>

Needs a Debug build of AWE in a loaded save ('awe capacity' and 'awe idle' print capacity and idle spots).
Prints PASS or FAIL per check and a SUMMARY line, and resets the options at the end.
"""
import os
import re
import subprocess
import sys
import time

S1 = r'F:\Projects\Mods\Schedule1\Workspace\tools\bridge\s1.py'
SLOT = sys.argv[1]
passed = failed = 0


def run(cmd):
    r = subprocess.run([sys.executable, S1, '--slot', SLOT, 'run', cmd], capture_output=True, text=True,
                       encoding='utf-8', errors='replace')
    return r.stdout + r.stderr


def result(ok, name, detail=''):
    global passed, failed
    passed += bool(ok)
    failed += not ok
    print(('PASS ' if ok else 'FAIL ') + name + (' ' + detail if detail else ''))


def capacities():
    time.sleep(2)
    out = run('awe capacity')
    return {m[0]: int(m[1]) for m in re.findall(r'\[Capacity\] (.+?) capacity=(\d+) ', out)}


def pick(caps, word):
    return next((n for n in caps if word.lower() in n.lower()), None)


for key in ('extrabarn', 'extramotel', 'employeecapacity', 'enableemployeecapacityoverride'):
    run('awe reset property.' + key)
base = capacities()
barn, motel = pick(base, 'barn'), pick(base, 'motel')
result(barn and motel, 'properties-listed', str(base))
if barn and motel:
    idle = run('awe idle')
    m = re.search(re.escape(motel) + r': points=(\d+)', idle)
    spots = int(m.group(1)) if m else -1

    run('awe set property.extrabarn 3')
    now = capacities()
    result(now[barn] == base[barn] + 3, 'bonus-adds', '%s %d -> %d' % (barn, base[barn], now[barn]))
    others = {n: c for n, c in now.items() if n != barn and c != base[n]}
    result(not others, 'bonus-only-that-property', str(others))

    run('awe set property.employeecapacity 12')
    run('awe set property.enableemployeecapacityoverride on')
    now = capacities()
    result(now[barn] == 15, 'bonus-on-top-of-override', '%s %d' % (barn, now[barn]))
    run('awe reset property.enableemployeecapacityoverride')
    run('awe reset property.employeecapacity')
    run('awe reset property.extrabarn')
    now = capacities()
    result(now == base, 'reset-restores', str({n: (base[n], c) for n, c in now.items() if c != base[n]}))

    run('awe set property.extramotel 2')
    now = capacities()
    want = 0 if base[motel] == 0 and spots == 0 else base[motel] + 2
    result(now[motel] == want, 'motel-without-spot-takes-nobody' if want == 0 else 'motel-bonus',
           '%s own %d, idle spots %d, now %d' % (motel, base[motel], spots, now[motel]))
    run('awe reset property.extramotel')

print('SUMMARY awe-property-limits pass=%d fail=%d' % (passed, failed))
sys.exit(1 if failed else 0)
