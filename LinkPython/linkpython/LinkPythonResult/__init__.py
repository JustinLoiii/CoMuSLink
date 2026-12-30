from .LinkPythonData import LinkPythonData


def __getattr__(name):
    if name == "LinkPythonPlot":
        from .LinkPythonMap import LinkPythonPlot

        globals()[name] = LinkPythonPlot
        return LinkPythonPlot
    raise AttributeError(f"module {__name__!r} has no attribute {name!r}")
