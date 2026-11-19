"""Export every batch with manual intervals and original quality; retain incomplete events."""
import argparse
import json
from pathlib import Path
p=argparse.ArgumentParser(description=__doc__)
p.add_argument('--record',required=True); p.add_argument('--events',required=True); p.add_argument('--output',required=True)
a=p.parse_args()
events=[json.loads(s) for s in Path(a.events).read_text(encoding='utf8').splitlines()]
intervals=[]; pending={}
for e in events:
    parts=e['annotation'].split()
    if len(parts)!=4 or parts[0] not in ('start','end') or parts[1] not in ('neutral','fear_related'): continue
    action,label,trial,stimulus=parts; key=(e['subject'],trial,stimulus,label)
    if action=='start':
        if key in pending: intervals.append(dict(**pending[key],end=None,incomplete=True))
        pending[key]=dict(subject=e['subject'],trial=trial,stimulus=stimulus,label=label,start=e['host_timestamp'])
    elif key in pending: intervals.append(dict(**pending.pop(key),end=e['host_timestamp'],incomplete=False))
    else: intervals.append(dict(subject=e['subject'],trial=trial,stimulus=stimulus,label=label,start=None,end=e['host_timestamp'],incomplete=True))
intervals += [dict(**e,end=None,incomplete=True) for e in pending.values()]
with open(a.output,'x',encoding='utf8') as out:
    out.write(json.dumps(dict(type='annotation_manifest',events=events,intervals=intervals,
        recording=a.record,metadata=a.record+'.metadata.json',label_warning='fear_related is manual interval, not verified fear onset; no automatic training labels'))+'\n')
    for line in Path(a.record).read_text(encoding='utf8').splitlines():
        b=json.loads(line)
        b['manual_interval_candidates']=[i for i in intervals if i['start'] is not None and i['end'] is not None and i['start']<=b['received']<=i['end']]
        out.write(json.dumps(b)+'\n')
