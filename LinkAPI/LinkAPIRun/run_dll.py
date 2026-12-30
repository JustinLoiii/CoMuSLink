import os
import platform
import ctypes
import sys
import shutil
import tempfile

def run_dll(project_dir):
    project_dir = os.path.abspath(project_dir)
    data_dir = os.path.join(project_dir, 'Data.in')
    if not os.path.isdir(data_dir):
        print("Data.in directory not found:", data_dir)
        return 1
    staging_dir = None
    run_dir = project_dir
    # The native Windows solver resolves its working-directory files through
    # narrow-character filesystem calls. Stage non-ASCII project paths in an
    # ASCII temporary directory, then copy Data.out back to the requested
    # project. This keeps Chinese project/user names usable through HTTP.
    has_non_ascii = any(ord(character) > 127 for character in project_dir)
    if platform.system() == 'Windows' and has_non_ascii:
        staging_dir = tempfile.mkdtemp(prefix='linkapi-run-')
        shutil.copytree(data_dir, os.path.join(staging_dir, 'Data.in'))
        os.makedirs(os.path.join(staging_dir, 'Data.out'), exist_ok=True)
        run_dir = staging_dir
    # The native SkyCoMuS DLL resolves Data.in/Data.out relative to its process
    # working directory. Set it inside the isolated runner so HTTP callers do
    # not depend on the Django server's launch directory.
    os.chdir(run_dir)
    system = platform.system()
    current_file_path = os.path.abspath(__file__)
    current_dir_path = os.path.dirname(current_file_path)

    if system == 'Windows':
        dll_path = os.path.join(current_dir_path, 'WinSkyCoMuS.dll')
        solver = ctypes.CDLL(dll_path)
        solver.RunModel.argtypes = [ctypes.c_wchar_p]
        solver.RunModel.restype = ctypes.c_int
        try:
            result = solver.RunModel(run_dir)
            print("DLL returned:", result)
            result = int(result)
            if staging_dir:
                output_dir = os.path.join(project_dir, 'Data.out')
                os.makedirs(output_dir, exist_ok=True)
                for name in os.listdir(os.path.join(staging_dir, 'Data.out')):
                    shutil.copy2(os.path.join(staging_dir, 'Data.out', name), os.path.join(output_dir, name))
                shutil.rmtree(staging_dir, ignore_errors=True)
            return result
        except Exception as e:
            print("Other Error:", e)
            if staging_dir:
                shutil.rmtree(staging_dir, ignore_errors=True)
            return 1
    elif system == 'Linux':
        dll_path = os.path.join(current_dir_path, 'LinuxSkyCoMuS.so')
        solver = ctypes.CDLL(dll_path)
        solver.RunModel.argtypes = [ctypes.c_char_p]
        solver.RunModel.restype = ctypes.c_int
        try:
            result = solver.RunModel(ctypes.c_char_p(project_dir.encode('utf-8')))
            print("DLL returned:", result)
            return int(result)
        except Exception as e:
            print("Other Error:", e)
            return 1
    else:
        print("Unsupported platform:", system)
        return 1

if __name__ == "__main__":
    if len(sys.argv) != 2:
        print("Usage: python run_dll.py <project_dir>")
        sys.exit(2)
    else:
        sys.exit(run_dll(sys.argv[1]))
