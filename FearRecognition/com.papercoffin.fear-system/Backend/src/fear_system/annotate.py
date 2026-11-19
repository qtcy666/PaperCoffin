"""Append-only manual host-clock events; never interpreted as model predictions."""
import argparse
import json
import time
p=argparse.ArgumentParser(description=__doc__)
p.add_argument('--output',required=True)
p.add_argument('--subject',required=True)
p.add_argument('--session',required=True)
a=p.parse_args()
with open(a.output,'x',encoding='utf8') as f:
    print('Commands: start/end neutral|fear_related TRIAL STIMULUS; stimulus_onset TRIAL STIMULUS; subjective_fear_onset TRIAL STIMULUS; note TEXT; quit')
    while True:
        try: command=input('event> ')
        except (EOFError,KeyboardInterrupt): break
        stamp=time.time()
        if command.strip()=='quit': break
        f.write(json.dumps(dict(host_timestamp=stamp,subject=a.subject,session=a.session,
            annotation=command,source='manual_host_clock',timing_uncertainty='operator reaction and clock alignment unvalidated'))+'\n')
        f.flush()
