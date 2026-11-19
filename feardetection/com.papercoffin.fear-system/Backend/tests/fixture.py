"""Development-only localhost WebSocket fixture. Never real EEG or a fear model."""
import asyncio
import json
import time
import uuid
import websockets
done = None

async def connected(ws):
    session=uuid.uuid4().hex
    try:
        for seq in range(120):
            phase=min(seq//20,5)
            level=[0,2,0,1,2,None][phase]
            now=time.time()
            message=dict(protocol_version=1,seq=seq,session_id=session,
                mode='simulate',simulated=True,feature_version='muse-logpower-v1',
                model_version='simulation_fixture',model_status='fixture_binary_'+str(level) if phase<2 else 'fixture_level_'+str(level),
                valid=level is not None,stable=level is not None,
                fear_state='unknown' if level is None else 'non_fear' if level==0 else 'fear',
                state='unknown' if level is None else 'non_fear' if level==0 else 'fear',
                fear_level=level,fear_score=None,window_end=now,window_start=now-1,sent_at=now,
                unknown_reason='SIMULATED TEST',device_status='simulated',signal_status='simulated')
            if phase<2: message.pop('fear_level')
            await ws.send(json.dumps(message))
            await asyncio.sleep(.1)
    except websockets.ConnectionClosed:
        pass
    finally:
        done.set()

async def main():
    global done
    done=asyncio.Event()
    async with websockets.serve(connected,'127.0.0.1',18767):
        print('SIMULATED EEG FIXTURE ready',flush=True)
        await asyncio.wait_for(done.wait(),60)

asyncio.run(main())
