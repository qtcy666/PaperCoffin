"""Integration checks against the frozen executable, never a Python backend."""
import asyncio
import json
import os
from pathlib import Path
import socket
import subprocess
import tempfile
import time
import uuid
import websockets

import sys
root = Path(sys.argv[1]).resolve()
exe = root/'EEG/PaperCoffinEEG/PaperCoffinEEG.exe'

async def main():
    results = []
    with tempfile.TemporaryDirectory(dir=root) as folder:
        folder = Path(folder)
        for invalid in (False, True):
            with socket.socket() as sock:
                sock.bind(('127.0.0.1',0)); port = sock.getsockname()[1]
            (folder/'invalid.json').write_text('{}')
            config = folder/'player.json'
            config.write_text(json.dumps(dict(port=port, mac='', model='invalid.json' if invalid else '')))
            token = uuid.uuid4().hex
            start = time.perf_counter()
            with open(folder/'stderr.txt','w') as err:
                child = subprocess.Popen([str(exe),'--config',str(config),'--token',token,'--parent',str(os.getpid())],
                    stdout=err, stderr=err, creationflags=subprocess.CREATE_NO_WINDOW,
                    env=dict(os.environ, PYTHONPATH='', PYTHONHOME=''))
                try:
                    while True:
                        if child.poll() is not None: raise AssertionError((folder/'stderr.txt').read_text())
                        try:
                            ws = await websockets.connect(f'ws://127.0.0.1:{port}/{token}',open_timeout=.5)
                            break
                        except OSError:
                            if time.perf_counter()-start > 20: raise
                            await asyncio.sleep(.1)
                    async with ws:
                        message = json.loads(await asyncio.wait_for(ws.recv(),5))
                        assert message['service_ready'] and message['fear_state']=='unknown'
                        assert message['mode']=='device' and not message['simulated']
                        assert message['fear_score'] is None
                        assert message['model_status'].startswith('rejected' if invalid else 'unavailable')
                        results.append(dict(case='invalid_model' if invalid else 'missing_device_model',readiness_ms=(time.perf_counter()-start)*1000,message=message))
                        await ws.send('shutdown')
                    try: await asyncio.to_thread(child.wait,5)
                    except subprocess.TimeoutExpired:
                        child.kill(); child.wait(); results[-1]['driver_shutdown']='bounded forced stop required'
                finally:
                    if child.poll() is None: child.kill(); child.wait()
        # An occupied port must terminate rather than attach to someone else's server.
        with socket.socket() as sock:
            sock.bind(('127.0.0.1',port)); sock.listen()
            child = subprocess.Popen([str(exe),'--config',str(config),'--token',token,'--parent',str(os.getpid())],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,creationflags=subprocess.CREATE_NO_WINDOW)
            try:
                code = await asyncio.to_thread(child.wait,15)
                assert code != 0
                results.append(dict(case='occupied_port',exit_code=code))
            finally:
                if child.poll() is None: child.kill(); child.wait()
    (root/'STAGE6_PACKAGE_TESTS.json').write_text(json.dumps(results,indent=2))
    print(json.dumps(results,indent=2))

asyncio.run(main())

