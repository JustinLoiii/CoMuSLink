"""Expand spatially uniform period rates into the native recharge records."""

import math


def expand_uniform_recharge(profile, dimensions, period_keys):
    if not isinstance(profile, dict) or set(profile) != {"cells", "rates"}:
        raise ValueError("'uniform' must contain 'cells' and 'rates'.")
    cells, rates = profile["cells"], profile["rates"]
    if not isinstance(cells, list) or not cells:
        raise ValueError("'uniform.cells' must be a nonempty list of [layer, row, column] triples.")
    if not isinstance(rates, dict) or set(rates) != set(period_keys):
        raise ValueError("'uniform.rates' must provide one rate for every configured stress period.")
    if any(
        type(rate) not in (int, float) or not math.isfinite(rate)
        for rate in rates.values()
    ):
        raise ValueError("Recharge rates must be finite numbers.")
    indexed_cells = set()
    for cell in cells:
        if not isinstance(cell, list) or len(cell) != 3 or any(
            type(index) is not int or not 1 <= index <= bound
            for index, bound in zip(cell, dimensions)
        ):
            raise ValueError("Each recharge cell must have valid one-based layer, row, and column indexes.")
        key = tuple(cell)
        if key in indexed_cells:
            raise ValueError("Recharge cell indexes must be unique.")
        indexed_cells.add(key)
    return {period: [[*cell, rate] for cell in cells] for period, rate in rates.items()}
