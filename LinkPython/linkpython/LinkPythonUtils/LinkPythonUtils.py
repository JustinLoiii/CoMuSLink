from linkpython.LinkPythonUtils import CONSTANTS
from linkpython.LinkPythonUtils.CONSTANTS import GRID_PKG_NAME


class LinkPythonUtils:

    def __init__(self, model):
        self._check(model)
        self._model = model
        self._grid_params = model.package[GRID_PKG_NAME]
        self._cms_dis = model.package[CONSTANTS.BCF_LYR_PKG_NAME] if CONSTANTS.BCF_LYR_PKG_NAME in model.package else \
            model.package[CONSTANTS.LPF_LYR_PKG_NAME]

    def _check(self, model):
        if CONSTANTS.BCF_LYR_PKG_NAME not in model.package and CONSTANTS.LPF_LYR_PKG_NAME not in model.package:
            raise ValueError(
                "Before setting the boundary, `linkpython.LinkPythonDisLpf` or `linkpython.LinkPythonDisBcf` should be set first.")
        if CONSTANTS.GRID_PKG_NAME not in model.package:
            raise ValueError("Before setting the boundary, `linkpython.LinkPythonGridPars` should be set first.")

    def point_to_shapefile(self, layer_id, output_path, crs_code=None):
        """
        Convert a DataFrame to a SHP file.

        :param crs_code:
        :param layer_id:
        :param output_path:
        :return:
        """
        import geopandas as gpd
        import pandas as pd
        from pyproj import CRS
        from shapely import Point

        if crs_code:
            crs = CRS.from_epsg(crs_code)
            if not crs.is_projected:
                raise ValueError(f"Coordinate system EPSG:{crs_code} is not a projected coordinate system")
        else:
            crs = CRS.from_string('PROJCS["Albers_Conic_Equal_Area",GEOGCS["GCS_Unknown_datum_based_upon_the_Krassowsky_1940_ellipsoid",DATUM["D_Krasovsky_1940",SPHEROID["Krasovsky_1940",6378245.0,298.3]],PRIMEM["Greenwich",0.0],UNIT["Degree",0.0174532925199433]],PROJECTION["Albers"],PARAMETER["false_easting",0.0],PARAMETER["false_northing",0.0],PARAMETER["central_meridian",105.0],PARAMETER["standard_parallel_1",25.0],PARAMETER["standard_parallel_2",47.0],PARAMETER["latitude_of_origin",0.0],UNIT["Meter",1.0]]')

        if layer_id < 0 or layer_id >= self._cms_dis.num_lyr:
            raise ValueError(f"'layer_id' should be greater than or equal to 0, and less than {self._cms_dis.num_lyr}.")

        layers, rows, cols = zip(
            *[(layer + 1, row + 1, col + 1) for layer in range(layer_id + 1) for row in range(self._cms_dis.num_row) for
              col in range(self._cms_dis.num_col)])
        df = pd.DataFrame({
            'ILYR': layers,
            'IROW': rows,
            'ICOL': cols,
            'CELLTOP': self._grid_params.top[layer_id].flatten().tolist(),
            'CELLBOT': self._grid_params.bot[layer_id].flatten().tolist(),
            'IBOUND': self._grid_params.ibound[layer_id].flatten().tolist()
        })

        center_tuple = self.get_layer_centers()
        geometry = [Point(xy) for xy in center_tuple]
        gdf = gpd.GeoDataFrame(df, geometry=geometry)
        gdf.to_file(output_path, driver='ESRI Shapefile', crs=crs)

    def get_layer_centers(self) -> list:
        start_x = self._cms_dis.x_coord
        start_y = self._cms_dis.y_coord
        x_list = self._cms_dis.col_space
        y_list = self._cms_dis.row_space
        centers = []
        current_y = start_y
        for y_width in y_list:
            current_x = start_x
            current_y -= y_width / 2
            for x_width in x_list:
                current_x += x_width / 2
                centers.append((current_x, current_y))
                current_x += x_width / 2
            current_y -= y_width / 2
        return centers
