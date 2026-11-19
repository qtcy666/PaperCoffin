"""Restricted packaged player entry point: device only, no recording or simulation."""
import argparse
import asyncio
import ctypes
import json
import os
from pathlib import Path
from .service import run


def main():
    p = argparse.ArgumentParser()
    p.add_argument('--config', required=True)
    p.add_argument('--token', required=True)
    p.add_argument('--parent', type=int, required=True)
    a = p.parse_args()
    config = json.loads(Path(a.config).read_text(encoding='utf-8-sig'))
    port = config.get('port', 8765)
    if type(port) is not int or not 1024 <= port <= 65535:
        raise ValueError('Invalid localhost port')
    model = config.get('model') or None
    if model:
        model = str((Path(a.config).parent / model).resolve())
    args = argparse.Namespace(mode='device', window=1., seconds=float('inf'), port=port,
        mac=config.get('mac', ''), model=model, demo_states=False, smoothing=.3,
        hysteresis=.2, input=None, record=None, messages=None, diagnostics=None,
        token=a.token, stop_event=asyncio.Event(), player=True)

    async def supervise():
        # Holding the process handle avoids PID reuse; parent death kills even a stuck driver.
        kernel = ctypes.WinDLL('kernel32', use_last_error=True)
        kernel.OpenProcess.restype = ctypes.c_void_p
        handle = kernel.OpenProcess(0x00100000, False, a.parent)
        if not handle:
            raise RuntimeError('Parent is unavailable')
        kernel.WaitForSingleObject.argtypes = [ctypes.c_void_p, ctypes.c_uint32]
        kernel.CloseHandle.argtypes = [ctypes.c_void_p]
        async def watch():
            while True:
                if kernel.WaitForSingleObject(handle, 0) == 0:
                    os._exit(0)
                await asyncio.sleep(.2)
        task = asyncio.create_task(watch())
        try:
            await run(args)
        finally:
            task.cancel()
            kernel.CloseHandle(handle)
    asyncio.run(supervise())


if __name__ == '__main__':
    main()
