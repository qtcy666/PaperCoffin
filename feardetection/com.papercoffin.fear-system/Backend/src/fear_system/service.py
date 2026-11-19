"""python -m fear_system.service --mode simulate --seconds 10 --record run.jsonl"""
import argparse
import asyncio
import importlib.metadata
import json
from pathlib import Path
import time
import uuid
import numpy as np
from .core import CHANNELS, Config, Pipeline
from .inference import Bundle, Temporal

def athena_info():
    from brainflow.board_shim import BoardShim, BoardIds
    version=importlib.metadata.version('brainflow')
    board=BoardIds.MUSE_S_ATHENA_BOARD.value  # Fail closed on old ANTHENA releases.
    desc=BoardShim.get_board_descr(board)
    names=BoardShim.get_eeg_names(board)
    rows=BoardShim.get_eeg_channels(board)
    if len(names)!=len(rows) or any(names.count(c)!=1 for c in CHANNELS):
        raise ValueError('Unverified Athena channel mapping')
    fs=BoardShim.get_sampling_rate(board)
    if board!=67: raise ValueError('Unexpected board ID')
    if fs!=256: raise ValueError('Unexpected sampling rate')
    return dict(brainflow=version,board_id=board,enum='MUSE_S_ATHENA_BOARD',
                other_info='preset=p1041;low_latency=true',brainflow_preset=0,
                rows=[rows[names.index(c)] for c in CHANNELS],channels=CHANNELS,
                timestamp_row=BoardShim.get_timestamp_channel(board),sfreq=fs,
                unit='uV',timestamp_source='BrainFlow timestamp; device clock synchronization unverified',
                descriptor=desc)

async def run(args):
    import websockets
    cfg=Config(window=args.window)
    pipe=Pipeline(cfg)
    model=None; model_status='unavailable'
    if args.model:
        try: model=Bundle(args.model,cfg); model_status=model.status
        except (ValueError, KeyError, OSError, TypeError) as e: model_status='rejected: '+str(e)
    temporal=Temporal(model.threshold if model else 0, args.smoothing, args.hysteresis)
    if args.demo_states and args.mode=='device': raise ValueError('Demo forbidden in device mode')
    clients=set()
    stop_event=getattr(args,'stop_event',None)
    async def connected(ws):
        if getattr(args,'token',None) and ws.request.path != '/'+args.token:
            await ws.close(code=1008); return
        clients.add(ws)
        try:
            async for command in ws:
                if stop_event is not None and command=='shutdown': stop_event.set()
        finally: clients.discard(ws)
    session=str(uuid.uuid4()); seq=0; board=None; replay=[]
    diag=dict(mode=args.mode,config=cfg.metadata(),batch_intervals=[],transport_latency=None,
              feature_batch_ms=[],inference_ms=[],send_ms=[],
              transport_limit='BrainFlow clock / BLE batching not independently synchronized')
    if args.mode=='device':
        from brainflow.board_shim import BoardShim,BrainFlowInputParams
        info=athena_info(); diag['device']=info
        params=BrainFlowInputParams(); params.other_info=info['other_info']; params.mac_address=args.mac
        board=BoardShim(info['board_id'],params)
    if args.mode=='replay':
        if not args.input: raise ValueError('--input required')
        replay=[b for b in (json.loads(s) for s in Path(args.input).read_text().splitlines()) if 'eeg' in b]
        for b in replay:
            if b['channels']!=CHANNELS or b['unit']!='uV' or b['sfreq']!=256:
                raise ValueError('Recording metadata mismatch')
    record=open(args.record,'x',encoding='utf8') if args.record else None
    if record:
        with open(args.record+'.metadata.json','x',encoding='utf8') as f:
            json.dump(dict(session=session,mode=args.mode,simulated=args.mode=='simulate',config=cfg.metadata(),device=diag.get('device'),quality='engineering amplitude/flat/gap screening; no contact impedance measurement'),f,indent=2)
    log=open(args.messages,'x',encoding='utf8') if args.messages else None
    start=time.monotonic(); epoch=time.time(); index=0; cursor=0; previous=None; latest=None
    first_sample=None; last_sample=None; total_samples=0
    device_task=None; retry_after=0.
    def read_device():
        if not board.is_prepared(): board.prepare_session(); board.start_stream()
        return board.get_board_data()
    try:
        # Connection is attempted inside the loop; failures remain device/unknown.
        async with websockets.serve(connected,'127.0.0.1',args.port,max_size=65536):
            while time.monotonic()-start<args.seconds and not (stop_event and stop_event.is_set()):
                now=time.time(); batch=None
                if args.mode=='simulate':
                    n=int((time.monotonic()-start)*256)-index
                    if n>0:
                        t=epoch+np.arange(index,index+n)/256
                        x=np.stack([20*np.sin(2*np.pi*(8+c)*t) for c in range(4)],1)
                        index+=n; batch=(t,x)
                elif args.mode=='replay':
                    if cursor<len(replay):
                        b=replay[cursor]
                        if time.monotonic()-start>=b['received']-replay[0]['received']:
                            shift=epoch-replay[0]['received']
                            batch=(np.array(b['timestamps'])+shift,np.array(b['eeg']))
                            cursor+=1
                else:
                    data=np.empty((11,0))
                    if device_task is None and time.monotonic()>=retry_after:
                        device_task=asyncio.create_task(asyncio.to_thread(read_device))
                    if device_task is not None and device_task.done():
                        try: data=device_task.result()
                        except Exception as exc:
                            diag['last_device_error']=str(exc)
                            pipe.reset(); latest=None; previous=None
                            retry_after=time.monotonic()+1.
                            try:
                                if board.is_prepared(): board.release_session()
                            except Exception: pass
                        device_task=None
                    if data.shape[1]: batch=(data[info['timestamp_row']],data[info['rows']].T)
                    # Preserve non-EEG streams separately; never pass these to Pipeline.
                    for preset in ((1,2) if device_task is None and data.shape[1] else ()):
                        try: aux=board.get_board_data(preset=preset) if board.is_prepared() else np.empty((0,0))
                        except Exception: aux=np.empty((0,0))
                        if record and aux.shape[1]:
                            # Separate file avoids replay interpreting AUX as EEG.
                            with open(args.record+'.aux.jsonl','a') as f:
                                f.write(json.dumps(dict(preset=preset,received=now,
                                    descriptor=BoardShim.get_board_descr(info['board_id'],preset),data=aux.tolist()))+'\n')
                windows=[]
                if batch is not None:
                    t,x=batch
                    if len(t):
                        if first_sample is None: first_sample=float(t[0])
                        last_sample=float(t[-1]); total_samples+=len(t)
                    if previous is not None: diag['batch_intervals'].append(now-previous)
                    previous=now
                    if record: record.write(json.dumps(dict(channels=CHANNELS,unit='uV',sfreq=256,
                        received=now,mode=args.mode,simulated=args.mode=='simulate',timestamps=t.tolist(),eeg=x.tolist()))+'\n')
                    tick=time.perf_counter(); windows=pipe.push(t,x)
                    diag['feature_batch_ms'].append((time.perf_counter()-tick)*1000)
                    if windows: latest=windows[-1]
                    if record:
                        record.write(json.dumps(dict(type='quality',received=now,windows=[dict(valid=w['valid'],reasons=w['reasons'],start=w['start'],end=w['end']) for w in windows]))+'\n')
                        record.flush()
                seq+=1
                reasons=[] if model else ['model_unavailable']
                if latest: reasons+=latest['reasons']
                if previous is None or now-previous>=.4:
                    reasons.append('stale'); pipe.reset(); latest=None
                score=None; state='unknown'
                if not latest: reasons.append('warmup_or_no_window')
                if latest and latest['valid'] and not reasons and windows:
                    tick=time.perf_counter(); score=model.score(latest['feature']); state=temporal.update(score)
                    diag['inference_ms'].append((time.perf_counter()-tick)*1000)
                elif latest and latest['valid'] and not reasons:
                    score=model.score(latest['feature']); state=temporal.state
                else: temporal.reset()
                if state=='unknown' and not reasons: reasons=['hysteresis_pending']
                if args.demo_states:
                    state=['non_fear','fear','unknown'][int((time.monotonic()-start)/2)%3]
                    score=None; model_status='simulation_fixture'; reasons=['scripted_visual_demo']
                message=dict(protocol_version=1,seq=seq,session_id=session,mode=args.mode,
                    window_start=latest['start'] if latest else 0,window_end=latest['end'] if latest else 0,
                    sent_at=time.time(),model_version=model.version if model else ('simulation_fixture' if args.demo_states else 'unavailable'),feature_version='muse-logpower-v1',
                    state=state,decision_score=score,valid=state!='unknown',quality_reasons=reasons,stable=state!='unknown',
                    timestamp=now,fear_state=state,fear_score=score,model_status=model_status,
                    fear_level=0 if state=='non_fear' else 2 if state=='fear' else None,
                    service_ready=True,device_status='streaming' if previous is not None and now-previous<.4 else 'disconnected',
                    signal_status='valid' if latest and latest['valid'] else 'unavailable',
                    unknown_reason=';'.join(reasons) if state=='unknown' else '',
                    simulated=args.mode=='simulate' or args.demo_states or (args.mode=='replay' and any(b.get('simulated',b.get('mode')=='simulate') for b in replay)),score_kind='raw_decision_not_probability')
                payload=json.dumps(message,allow_nan=False)
                if log: log.write(payload+'\n')
                for client in list(clients):
                    try:
                        tick=time.perf_counter(); await asyncio.wait_for(client.send(payload),.02)
                        diag['send_ms'].append((time.perf_counter()-tick)*1000)
                    except (TimeoutError,websockets.ConnectionClosed): clients.discard(client)
                await asyncio.sleep(.1)
                if getattr(args,'player',False):
                    for key in ('batch_intervals','feature_batch_ms','inference_ms','send_ms'):
                        del diag[key][:-100]
    finally:
        if device_task is not None:
            try: await device_task
            except Exception: pass
        if board:
            try:
                if board.is_prepared(): board.stop_stream(); board.release_session()
            except Exception as exc: diag['cleanup_error']=str(exc)
        if record: record.close()
        if log: log.close()
        diag['anomalies']=dict(pipe.stats)
        diag['sample_count']=total_samples
        diag['observed_rate_including_gaps']=(total_samples-1)/(last_sample-first_sample) if total_samples>1 and last_sample>first_sample else None
        diag['rate_note']='Timestamp-span estimate; clock jumps/gaps bias estimate; not independent device measurement'
        if args.diagnostics:
            Path(args.diagnostics).write_text(json.dumps(diag,indent=2),encoding='utf8')

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--mode',choices=['simulate','replay','device'],required=True)
    p.add_argument('--window',type=float,choices=[.5,.75,1],default=1)
    p.add_argument('--seconds',type=float,default=60)
    p.add_argument('--port',type=int,default=8765)
    p.add_argument('--mac',default='')
    p.add_argument('--model'); p.add_argument('--demo-states',action='store_true')
    p.add_argument('--smoothing',type=float,default=.3); p.add_argument('--hysteresis',type=float,default=.2)
    p.add_argument('--input'); p.add_argument('--record'); p.add_argument('--messages')
    p.add_argument('--diagnostics',default='diagnostics.json')
    asyncio.run(run(p.parse_args()))

if __name__=='__main__': main()
