"""
LinkPython
=====
Provides
  1. A numerical modeling interface for groundwater simulation.
"""
from .LinkPythonDis import *
from .LinkPythonResult import LinkPythonData
from .LinkPythonPackage import *
from .LinkPythonUtils import *


def __getattr__(name):
    if name == "LinkPythonPlot":
        from .LinkPythonResult import LinkPythonPlot

        globals()[name] = LinkPythonPlot
        return LinkPythonPlot
    raise AttributeError(f"module {__name__!r} has no attribute {name!r}")
