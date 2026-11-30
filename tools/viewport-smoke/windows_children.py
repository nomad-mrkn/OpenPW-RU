"""Retain handles to the packaged launcher's descendants for exit and ownership checks."""

import _winapi
import ctypes as c
import subprocess
from ctypes import wintypes as w
from pathlib import Path


class ProcessEntry(c.Structure):
    _fields_ = [
        ("size", w.DWORD), ("usage", w.DWORD), ("pid", w.DWORD), ("heap", c.c_size_t),
        ("module", w.DWORD), ("threads", w.DWORD), ("parent", w.DWORD),
        ("priority", w.LONG), ("flags", w.DWORD), ("name", w.WCHAR * 260),
    ]


KERNEL = c.WinDLL("kernel32", use_last_error=True)
for name, result, arguments in (
    ("CreateToolhelp32Snapshot", w.HANDLE, (w.DWORD, w.DWORD)),
    ("Process32FirstW", w.BOOL, (w.HANDLE, c.POINTER(ProcessEntry))),
    ("Process32NextW", w.BOOL, (w.HANDLE, c.POINTER(ProcessEntry))),
    ("QueryFullProcessImageNameW", w.BOOL, (w.HANDLE, w.DWORD, w.LPWSTR, c.POINTER(w.DWORD))),
):
    api = getattr(KERNEL, name)
    api.restype = result
    api.argtypes = arguments


class OwnedChild:
    def __init__(self, pid, parent, handle, image):
        self.pid = pid
        self.parent = parent
        self.handle = handle
        self.image = image

    @classmethod
    def find(cls, parent, image):
        snapshot = KERNEL.CreateToolhelp32Snapshot(2, 0)  # TH32CS_SNAPPROCESS
        if snapshot == c.c_void_p(-1).value:
            raise c.WinError(c.get_last_error())
        entry = ProcessEntry(size=c.sizeof(ProcessEntry))
        try:
            found = KERNEL.Process32FirstW(snapshot, c.byref(entry))
            while found:
                if entry.parent == parent and entry.name.casefold() == image.name.casefold():
                    # SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_TERMINATE
                    handle = _winapi.OpenProcess(0x101001, False, entry.pid)
                    path = c.create_unicode_buffer(32768)
                    size = w.DWORD(len(path))
                    if KERNEL.QueryFullProcessImageNameW(handle, 0, path, c.byref(size)) and Path(path.value) == image:
                        return cls(entry.pid, parent, handle, path.value)
                    _winapi.CloseHandle(handle)
                found = KERNEL.Process32NextW(snapshot, c.byref(entry))
        finally:
            _winapi.CloseHandle(snapshot)
        return None

    def poll(self):
        if _winapi.WaitForSingleObject(self.handle, 0) == _winapi.WAIT_OBJECT_0:
            return _winapi.GetExitCodeProcess(self.handle)
        return None

    def wait(self, timeout):
        if _winapi.WaitForSingleObject(self.handle, int(timeout * 1000)) != _winapi.WAIT_OBJECT_0:
            raise subprocess.TimeoutExpired(self.image, timeout)
        return _winapi.GetExitCodeProcess(self.handle)

    def terminate(self):
        _winapi.TerminateProcess(self.handle, 1)

    def close(self):
        _winapi.CloseHandle(self.handle)
