# LinkAPI reference

The [Hampen Lake example](README.md#run-the-hampen-lake-example) provides an executable collection with full model inputs. Use the collection for the model construction order.

## Completed run and model output

Submit `POST /api/run/` with `user_name` and `project_name`. On success the service returns HTTP 200 with `success`, a unique `run_id`, `results_url` and `viewer_url`.

| Method and route | Result |
| --- | --- |
| `GET /api/results/{run_id}/` | Model dimensions, stress-period count, time unit and links to native output files |
| `GET /api/results/{run_id}/lake-stage/` | Period-end simulated lake stages in metres, with elapsed time in the model time unit |
| `GET /api/results/{run_id}/files/{filename}/` | Download a file listed in the completed run |

The lake-stage endpoint returns HTTP 404 when the run does not provide `LAKBD.out`.

The recharge endpoint `POST /api/linkAPIRCH/` accepts `data` with cell-by-cell period records or a `uniform` object with `cells` and `rates`. In the latter form, each cell is a one-based `[layer, row, column]` triple, and the `rates` object uses stress period numbers as keys.

## 1. Create SkyCoMuS Model

### Endpoint: Create SkyCoMuS Model

- **URL:** `/api/createModel/`
- **Method:** `POST`,`DELETE`
- **Description:** 
  - `POST`: Create a new SkyCoMuS model with the provided user name and project name.
  - `DELETE`: Delete SkyCoMuS model project for a specified user and project.

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:

  - `201 CREATED` if control parameters are successfully created or updated.
  - `400 BAD REQUEST` if there are validation errors in the request data.

- Body:

  - Success:

    ```json
    {
        "success": "SkyCoMuS Model Created Successfully"
    }
    ```

  - Error (if applicable): JSON object containing error details.

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

### Example Request

#### POST Request

```http
POST /api/createModel/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json
{
    "user_name": "wzj",
    "project_name": "test"
}
```

#### DELETE Request

```http
DELETE /api/createModel/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

------

## 2. SkyCoMuS Control Parameters

### Endpoint: SkyCoMuS Control Parameters

- **URL:** `/api/linkAPICtrlPars/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve SkyCoMuS control parameters for a specified user and project.
  - `POST`: Create or update SkyCoMuS control parameters for a specified user and project.
  - `DELETE`: Delete SkyCoMuS control parameters for a specified user and project.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its control parameters are not found.
- **Body:** JSON object containing SkyCoMuS control parameters.

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- Additional parameters for SkyCoMuS control parameters.

#### Response

- Status Code:

  - `201 CREATED` if control parameters are successfully created or updated.
  - `404 NOT FOUND` if the specified SkyCoMuS model is not found.
  - `400 BAD REQUEST` if there are validation errors in the request data.

- Body:

  - Success:

    ```json
    {
        "success": "SkyCoMuS control parameters saved successfully"
    }
    ```

    or

    ```json
    {
        "success": "SkyCoMuS control parameters updated successfully"
    }
    ```

  - Error (if applicable): JSON object containing error details.

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `204 NO CONTENT` if control parameters are successfully deleted.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its control parameters are not found.
- **Body:** None

### Example Requests

#### GET Request

```http
GET /api/linkAPICtrlPars/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPICtrlPars/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json
{
    "user_name": "wzj",
    "project_name": "test",
    "num_layer": 2,
    "num_row": 10,
    "num_col": 10,
    "dim_unit": "m",
    "time_unit": "day",
    ...
    // Other control parameters
}
```

#### DELETE Request

```http
DELETE /api/linkAPICtrlPars/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

____

## 3. SkyCoMuS Output Parameters

### Endpoint: SkyCoMuS Output Parameters

- **URL:** `/api/linkAPIOutPars/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve SkyCoMuS output parameters for a specified user and project.
  - `POST`: Create or update SkyCoMuS output parameters for a specified user and project.
  - `DELETE`: Delete SkyCoMuS output parameters for a specified user and project.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its output parameters are not found.
- **Body:** JSON object containing SkyCoMuS output parameters.

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- Additional parameters for SkyCoMuS output parameters.

#### Response

- Status Code:

  - `201 CREATED` if output parameters are successfully created or updated.
  - `404 NOT FOUND` if the specified SkyCoMuS model is not found.
  - `400 BAD REQUEST` if there are validation errors in the request data.

- Body:

  - Success:

    ```json
    {
        "success": "SkyCoMuS output parameters saved successfully"
    }
    ```

    or

    ```json
    {
        "success": "SkyCoMuS output parameters updated successfully"
    }
    ```

  - Error (if applicable): JSON object containing error details.

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `204 NO CONTENT` if output parameters are successfully deleted.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its output parameters are not found.
- **Body:** None

### Example Requests

#### GET Request

```http
GET /api/linkAPIOutPars/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPIOutPars/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json

{
    "user_name": "wzj",
    "project_name": "test",
    "gdw_bd": 2,
    "lyr_bd": 1,
    "cell_bd": 0,
    ...
    // Other output parameters
}
```

#### DELETE Request

```http
DELETE /api/linkAPIOutPars/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

____

## 4. SkyCoMuS Space Parameters

### Endpoint: SkyCoMuS Space Parameters

- **URL:** `/api/linkAPISpace/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve SkyCoMuS space parameters for a specified user and project.
  - `POST`: Create or update SkyCoMuS space parameters for a specified user and project.
  - `DELETE`: Delete SkyCoMuS space parameters for a specified user and project.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if `user_name` or `project_name` parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its space parameters are not found.
- **Body:** JSON object containing SkyCoMuS space parameters.

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data`(object): JSON object containing space parameters.
  - `atti` (list): List of strings containing attribute types ('R' or 'C').
  - `num_id` (list): List of integers representing IDs.
  - `delt` (list): List of floats representing deltas.

#### Response

- Status Code:

  - `201 CREATED` if space parameters are successfully created or updated.
  - `400 BAD REQUEST` if there are validation errors in the request data.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its related parameters are not found.

- Body:

  - Success:

    ```json
    {
        "success": "SkyCoMuS space parameters saved successfully"
    }
    ```

    or

    ```json
    {
        "success": "SkyCoMuS space parameters updated successfully"
    }
    ```

  - Error (if applicable): JSON object containing error details.

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `204 NO CONTENT` if space parameters are successfully deleted.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its space parameters are not found.
- **Body:** None

### Example Requests

#### GET Request

```http
GET /api/linkAPISpace/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPISpace/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json

{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "atti": ["C", "R", "R", "R", "R", "R", "R", "R", "R", "R", "R", "R", "R", "R", "R", "R", "R", "R", "R", "R", "R"],
        "num_id": [1, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20],
        "delt": [50,493.0318145, 453.5892693, 417.3021278, 383.9179575, 353.2045209, 324.9481593, 298.9523065,
                      275.036122, 253.0332322, 232.7905737, 214.1673278, 197.0339415, 181.2712262, 166.7695281,
                      153.4279659, 141.1537286, 129.8614303, 119.4725159, 109.9147146, 101.1215374]
    }
}
```

#### DELETE Request

```http
DELETE /api/linkAPISpace/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

### Notes

- For `POST` requests, provide all required space parameters in the `data` object within the request body.
- Validation checks are performed on the provided data to ensure its integrity and correctness.
- The endpoint ensures that the `LinkAPICtrlParsModel` associated with the given SkyCoMuS model exists and has all the required fields.
- Ensure to handle errors appropriately based on the response status codes.

____

## 5. SkyCoMuS LPF Layer Property Parameters

### Endpoint: SkyCoMuS LPF Layer Property Parameters

- **URL:** `/api/linkAPILpfProperty/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve SkyCoMuS LPF layer property parameters for a specified user and project.
  - `POST`: Create or update SkyCoMuS LPF layer property parameters for a specified user and project.
  - `DELETE`: Delete SkyCoMuS LPF layer property parameters for a specified user and project.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if `user_name` or `project_name` parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its LPF layer property parameters are not found.
- **Body:** JSON object containing SkyCoMuS LPF layer property parameters.

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data `(object): JSON object containing LPF layer property parameters.
  - `type` (list): List of integers representing types (0 or 1).
  - `cbd` (list): List of integers representing CBD values (0 or 1).
  - `ibs` (list): List of integers representing IBS values (0 or 1).

#### Response

- Status Code:

  - `201 CREATED` if LPF layer property parameters are successfully created or updated.
  - `400 BAD REQUEST` if there are validation errors in the request data.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its related parameters are not found.

- Body:

  - Success:

    ```json
    {
        "success": "SkyCoMuS LPF layer property parameters saved successfully"
    }
    ```

    or

    ```json
    {
        "success": "SkyCoMuS LPF layer property parameters updated successfully"
    }
    ```

  - Error (if applicable): JSON object containing error details.

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- **Status Code:**
  - `204 NO CONTENT` if LPF layer property parameters are successfully deleted.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its LPF layer property parameters are not found.
- **Body:** None

### Example Requests

#### GET Request

```http
GET /api/linkAPILpfProperty/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPILpfProperty/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json

{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "type": [1],
        "cbd": [0],
        "ibs": [0]
    }
}
```

#### DELETE Request

```http
DELETE /api/linkAPILpfProperty/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

### Notes

- For `POST` requests, provide all required LPF layer property parameters in the `data` object within the request body.
- Validation checks are performed on the provided data to ensure its integrity and correctness.
- The endpoint ensures that the `LinkAPICtrlParsModel` associated with the given SkyCoMuS model exists and has the required fields.
- Ensure to handle errors appropriately based on the response status codes.

____

## 6. SkyCoMuS BCF Layer Property Parameters

### Endpoint: SkyCoMuS BCF Layer Property Parameters

- **URL:** `/api/linkAPIBcfProperty/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve SkyCoMuS BCF layer property parameters for a specified user and project.
  - `POST`: Create or update SkyCoMuS BCF layer property parameters for a specified user and project.
  - `DELETE`: Delete SkyCoMuS BCF layer property parameters for a specified user and project.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if `user_name` or `project_name` parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its BCF layer property parameters are not found.
- **Body:** JSON object containing SkyCoMuS BCF layer property parameters.

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data`(object): JSON object containing BCF layer property parameters.
  - `type` (list): List of integers representing types (0, 1, 2, or 3).
  - `trpy` (list): List of floats representing TRPY values (positive numbers).
  - `ibs` (list): List of integers representing IBS values (0 or 1).

#### Response

- Status Code:

  - `201 CREATED` if BCF layer property parameters are successfully created or updated.
  - `400 BAD REQUEST` if there are validation errors in the request data.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its related parameters are not found.

- Body:

  - Success:

    ```json
    json{
        "success": "SkyCoMuS BCF layer property parameters saved successfully"
    }
    ```

    or

    ```json
    {
        "success": "SkyCoMuS BCF layer property parameters updated successfully"
    }
    ```

  - Error (if applicable): JSON object containing error details.

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- **Status Code:**
  - `204 NO CONTENT` if BCF layer property parameters are successfully deleted.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its BCF layer property parameters are not found.
- **Body:** None

### Example Requests

#### GET Request

```http
GET /api/linkAPIBcfProperty/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPIBcfProperty/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json

{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "type": [1],
        "trpy": [1.0],
        "ibs": [0]
    }
}
```

#### DELETE Request

```http
DELETE /api/linkAPIBcfProperty/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

### Notes

- For `POST` requests, provide all required BCF layer property parameters in the `data` object within the request body.
- Validation checks are performed on the provided data to ensure its integrity and correctness.
- The endpoint ensures that the `LinkAPICtrlParsModel` associated with the given SkyCoMuS model exists and has the required fields.
- Ensure to handle errors appropriately based on the response status codes.

____

## 7. SkyCoMuS Grid Parameters

### Endpoint: SkyCoMuS Grid Parameters

- **URL:** `/api/linkAPIGridPars/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve SkyCoMuS grid parameters for a specified user and project.
  - `POST`: Create or update SkyCoMuS grid parameters for a specified user and project.
  - `DELETE`: Delete SkyCoMuS grid parameters for a specified user and project.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if `user_name` or `project_name` parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its grid parameters are not found.
- **Body:** JSON object containing SkyCoMuS grid parameters.

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data `(object): JSON object containing grid parameters. It can contain any combination of the following parameters:
  - `"top"`: List of integers or floats representing top values.
  - `"bot"`: List of integers or floats representing bottom values.
  - `"ibound"`: List of integers representing ibound values.
  - `"shead"`: List of integers or floats representing shead values.
  - `"kx"`: List of integers or floats representing kx values.
  - `"transm"`: List of integers or floats representing transm values.
  - `"vcont"`: List of integers or floats representing vcont values.
  - `"sc1"`: List of integers or floats representing sc1 values.
  - `"sc2"`: List of integers or floats representing sc2 values.
  - `"wet_dry"`: List of integers or floats representing wet_dry values.
  - `"ky"`: List of integers or floats representing ky values.
  - `"kz"`: List of integers or floats representing kz values.
  - `"vkcb"`: List of integers or floats representing vkcb values.
  - `"tkcb"`: List of integers or floats representing tkcb values.

#### Response

- Status Code:

  - `201 CREATED` if grid parameters are successfully created or updated.
  - `400 BAD REQUEST` if there are validation errors in the request data.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its related parameters are not found.

- Body:

  - Success:

    ```json
    {
        "success": "SkyCoMuS grid parameters saved successfully"
    }
    ```

    or

    ```json
    {
        "success": "SkyCoMuS grid parameters updated successfully"
    }
    ```

  - Error (if applicable): JSON object containing error details.

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- **Status Code:**
  - `204 NO CONTENT` if grid parameters are successfully deleted.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its grid parameters are not found.
- **Body:** None

### Example Requests

#### GET Request

```http
GET /api/linkAPIGridPars/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPIGridPars/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json

{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "top": [50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50],
        "bot": [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
        "ibound": [-1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,-1],
        "shead":[0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10],
        "kx": [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1]
    }
}
```

#### DELETE Request

```http
DELETE /api/linkAPIGridPars/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

### Notes

- For `POST` requests, provide all required grid parameters in the `data` object within the request body.
- Validation checks are performed on the provided data to ensure its integrity and correctness.
- The endpoint ensures that the `LinkAPICtrlParsModel` associated with the given SkyCoMuS model exists and has the required fields.
- Ensure to handle errors appropriately based on the response status codes.

____

## 8. SkyCoMuS Period Parameters

### Endpoint: SkyCoMuS Period Parameters

- **URL:** `/api/linkAPIPeriod/
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve SkyCoMuS period parameters for a specified user and project.
  - `POST`: Create or update SkyCoMuS period parameters for a specified user and project.
  - `DELETE`: Delete SkyCoMuS period parameters for a specified user and project.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if `user_name` or `project_name` parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its period parameters are not found.
- **Body:** JSON object containing SkyCoMuS period parameters.

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `period`(object): JSON object containing period parameters. Each key represents a period index, and the value is an object containing:
  - `"period_len"` (int): Length of the period.
  - `"num_step"` (int): Number of steps in the period.
  - `"multr"` (number): Multiplier value for the period.

#### Response

- Status Code:

  - `201 CREATED` if period parameters are successfully created or updated.
  - `400 BAD REQUEST` if there are validation errors in the request data.
  - `404 NOT FOUND` if the specified SkyCoMuS model is not found.

- Body:

  - Success:

    ```json
    {
        "success": "SkyCoMuS period parameters saved successfully"
    }
    ```

    or

    ```json
    {
        "success": "SkyCoMuS period parameters updated successfully"
    }
    ```

  - Error (if applicable): JSON object containing error details.

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- **Status Code:**
  - `204 NO CONTENT` if period parameters are successfully deleted.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its period parameters are not found.
- **Body:** None

### Example Requests

#### GET Request

```http
GET /api/linkAPIPeriod/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPIPeriod/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json

{
    "user_name": "wzj",
    "project_name": "test",
    "period": {
        "1": {
            "period_len": 1,
            "num_step": 1,
            "multr": 1
        }
    }
}
```

#### DELETE Request

```http
DELETE /api/linkAPIPeriod/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

------

## 9. SkyCoMuS SHB Parameters

### Endpoint: SkyCoMuS SHB Parameters

- **URL:** `/api/linkAPISHB/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve **SHB (Transient Specified-Head Boundary)** parameters for a specified SkyCoMuS model.
  - `POST`: Create or update SHB parameters for a specified SkyCoMuS model.
  - `DELETE`: Delete SHB parameters for a specified SkyCoMuS model.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its SHB parameters are not found.
- **Body:** JSON object containing SHB parameters.

**Example Response:**

```json
{
    "data": {
        "1": [[1, 1, 1, 16, 17], [1, 1, 1, 17, 18]]
    }
}
```

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data` (JSON): SHB parameters in a nested dictionary format.

**Example Request:**

```json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, 1, 1], [1, 1, 1, 22, 1]]
    }
}
```

#### Response

- Status Code:
  - `201 CREATED` if SHB parameters are successfully created or updated.
  - `400 BAD REQUEST` if the request is malformed or required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its control parameters are not found.

**Body:**

- Success:

  ```json
  {
      "message": "SkyCoMuS SHB parameters saved successfully"
  }
  ```

  or

  ```json
  {
      "message": "SkyCoMuS SHB parameters updated successfully"
  }
  ```

- Error (if applicable): JSON object containing error details.

**Example Error Response:**

```json
{
    "error": "Invalid 'data' values: '1' must be a dictionary"
}
```

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `204 NO CONTENT` if SHB parameters are successfully deleted.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its SHB parameters are not found.

### Data Structure

The `data` field in the POST request body must follow this structure:

- A dictionary where keys are strings representing period numbers.
- Each value is a list of sublists.
- Each sublist represents a layer, row, column, and shead, ehead.

**Example:**

```json
{
    "period": [[layer, row, col, shead, ehead], ...],
    ...
}
```

### Example Requests

#### GET Request

```http
GET /api/linkAPISHB/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPISHB/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, 16, 17], [1, 1, 2, 16, 17]]
    }
}
```

#### DELETE Request

```http
DELETE /api/linkAPISHB/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

------

## 10. SkyCoMuS GHB Parameters

### Endpoint: SkyCoMuS GHB Parameters

- **URL:** `/api/linkAPIGHB/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve **GHB (General-Head Boundary)** parameters for a specified SkyCoMuS model.
  - `POST`: Create or update GHB parameters for a specified SkyCoMuS model.
  - `DELETE`: Delete GHB parameters for a specified SkyCoMuS model.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its GHB parameters are not found.
- **Body:** JSON object containing GHB parameters.

**Example Response:**

```json
{
    "data": {
        "1": [[1, 1, 1, 38, 38, 1000], [1, 1, 2, 38, 38, 1000]]
    }
}
```

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data` (JSON): GHB parameters in a nested dictionary format.

**Example Request:**

```json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, 38, 38, 1000], [1, 1, 2, 38, 38, 1000]]
    }
}
```

#### Response

- Status Code:
  - `201 CREATED` if GHB parameters are successfully created or updated.
  - `400 BAD REQUEST` if the request is malformed or required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its control parameters are not found.

**Body:**

- Success:

  ```json
  {
      "message": "SkyCoMuS GHB parameters saved successfully"
  }
  ```

  or

  ```json
  {
      "message": "SkyCoMuS GHB parameters updated successfully"
  }
  ```

- Error (if applicable): JSON object containing error details.

**Example Error Response:**

```json
{
    "error": "Invalid 'data' values: '1' must be a dictionary"
}
```

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `204 NO CONTENT` if GHB parameters are successfully deleted.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its GHB parameters are not found.

**Example Request:**

```http
DELETE /api/linkAPIGHB/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

**Example Response:**

- Success:

  ```http
  {
      "success": "SkyCoMuS GHB parameters deleted successfully!"
  }
  ```

- Error (if applicable): JSON object containing error details.

### Data Structure

The `data` field in the POST request body must follow this structure:

- A dictionary where keys are strings representing period numbers.
- Each value is a list of sublists.
- Each sublist represents a layer, row, column, and additional parameters.

**Example:**

```json
{
    "period": [[layer, row, col, shead, ehead, cond], ... ],
    ...
}
```

### Example Requests

#### GET Request

```http
GET /api/linkAPIGHB/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPIGHB/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, 38, 38, 1000], [1, 1, 2, 38, 38, 1000]]
    }
}
```

#### DELETE Request

```http
DELETE /api/linkAPIGHB/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

------

## 11. SkyCoMuS RCH Parameters

### Endpoint: SkyCoMuS RCH Parameters

- **URL:** `/api/linkAPIRCH/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve **RCH (Recharge)** parameters for a specified SkyCoMuS model.
  - `POST`: Create or update RCH parameters for a specified SkyCoMuS model.
  - `DELETE`: Delete RCH parameters for a specified SkyCoMuS model.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its RCH parameters are not found.
- **Body:** JSON object containing RCH parameters.

**Example Response:**

```json
{
    "data": {
        "1": [[1, 1, 1, 3.9473934323638e-06], [1, 1, 2, 3.9363763269537e-06]]
    },
    "rech": 2
}
```

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data` (JSON): RCH parameters in a nested dictionary format.
- `rech` (integer): Recharge parameter (1 or 2).

**Example Request:**

```json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
         "1": [[1, 1, 1, 3.9473934323638e-06], [1, 1, 2, 3.9363763269537e-06]]
    },
    "rech": 2
}
```

#### Response

- Status Code:
  - `201 CREATED` if RCH parameters are successfully created or updated.
  - `400 BAD REQUEST` if the request is malformed or required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its control parameters are not found.

**Body:**

- Success:

  ```json
  {
      "message": "SkyCoMuS RCH parameters saved successfully"
  }
  ```

  or

  ```json
  {
      "message": "SkyCoMuS RCH parameters updated successfully"
  }
  ```

- Error (if applicable): JSON object containing error details.

**Example Error Response:**

```json
{
    "error": "Invalid 'data' values: '1' must be a dictionary"
}
```

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `204 NO CONTENT` if RCH parameters are successfully deleted.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its RCH parameters are not found.

**Example Request:**

```http
DELETE /api/linkAPIRCH/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

**Example Response:**

- Success:

  ```json
  {
      "success": "SkyCoMuS RCH parameters deleted successfully!"
  }
  ```

- Error (if applicable): JSON object containing error details.

### Data Structure

The `data` field in the POST request body must follow this structure:

- A dictionary where keys are strings representing period numbers.
- Each value is a list of sublists.
- Each sublist represents a layer, row, column, and additional parameters.

**Example:**

```json
{
    "period": [[layer, row, col, rechr], ... ],
    ...
}
```

### Example Requests

#### GET Request

```http
GET /api/linkAPIRCH/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPIRCH/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
         "1": [[1, 1, 1, 3.9473934323638e-06], [1, 1, 2, 3.9363763269537e-06]]
    },
    "rech": 2
}
```

#### DELETE Request

```http
DELETE /api/linkAPIRCH/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

------

## 12. SkyCoMuS WEL Parameters

### Endpoint: SkyCoMuS WEL Parameters

- **URL:** `/api/linkAPIWEL/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve **WEL (Well)** parameters for a specified SkyCoMuS model.
  - `POST`: Create or update WEL parameters for a specified SkyCoMuS model.
  - `DELETE`: Delete WEL parameters for a specified SkyCoMuS model.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its WEL parameters are not found.
- **Body:** JSON object containing WEL parameters.

**Example Response:**

```json
{
    "data": {
        "1": [[1, 1, 1, -500, 0.1], [1, 1, 2, -500, 0.1]]
    }
}
```

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data` (JSON): WEL parameters in a nested dictionary format.

**Example Request:**

```json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, -500, 0.1], [1, 1, 2, -500, 0.1]]
    }
}
```

#### Response

- Status Code:
  - `201 CREATED` if WEL parameters are successfully created or updated.
  - `400 BAD REQUEST` if the request is malformed or required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its control parameters are not found.

**Body:**

- Success:

  ```json
  {
      "message": "SkyCoMuS WEL parameters saved successfully"
  }
  ```

  or

  ```json
  {
      "message": "SkyCoMuS WEL parameters updated successfully"
  }
  ```

- Error (if applicable): JSON object containing error details.

**Example Error Response:**

```json
{
    "error": "Invalid 'data' values: '1' must be a dictionary"
}
```

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `204 NO CONTENT` if WEL parameters are successfully deleted.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its WEL parameters are not found.

**Example Request:**

```http
DELETE /api/linkAPIWEL/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

**Example Response:**

- Success:

  ```json
  {
      "success": "SkyCoMuS WEL parameters deleted successfully!"
  }
  ```

- Error (if applicable): JSON object containing error details.

### Data Structure

The `data` field in the POST request body must follow this structure:

- A dictionary where keys are strings representing period numbers.
- Each value is a list of sublists.
- Each sublist represents a layer, row, column,wellr, and satthr.

**Example:**

```json
{
    "period": [[layer, row, col, wellr, satthr], ... ],
    ...
}
```

### Example Requests

#### GET Request

```http
GET /api/linkAPIWEL/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPIWEL/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, -500, 0.1], [1, 1, 2, -500, 0.1]]
    }
}
```

#### DELETE Request

```http
DELETE /api/linkAPIWEL/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

____

## 13. SkyCoMuS DRN Parameters

### Endpoint: SkyCoMuS DRN Parameters

- **URL:** `/api/linkAPIDRN/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve **DRN (Drain)** parameters for a specified SkyCoMuS model.
  - `POST`: Create or update DRN parameters for a specified SkyCoMuS model.
  - `DELETE`: Delete DRN parameters for a specified SkyCoMuS model.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its DRN parameters are not found.
- **Body:** JSON object containing DRN parameters.

**Example Response:**

```json
{
    "data": {
        "1": [[1, 1, 1, 38, 4], [1, 1, 1, 37, 4]]
    }
}
```

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data` (JSON): DRN parameters in a nested dictionary format.

**Example Request:**

```json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, 38, 4], [1, 1, 1, 37, 4]]
    }
}
```

#### Response

- Status Code:
  - `201 CREATED` if DRN parameters are successfully created or updated.
  - `400 BAD REQUEST` if the request is malformed or required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its control parameters are not found.

**Body:**

- Success:

  ```json
  {
      "message": "SkyCoMuS DRN parameters saved successfully"
  }
  ```

  or

  ```json
  {
      "message": "SkyCoMuS DRN parameters updated successfully"
  }
  ```

- Error (if applicable): JSON object containing error details.

**Example Error Response:**

```json
{
    "error": "Invalid 'data' values: '1' must be a dictionary"
}
```

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `204 NO CONTENT` if DRN parameters are successfully deleted.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its DRN parameters are not found.

**Example Request:**

```http
DELETE /api/linkAPIDRN/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

**Example Response:**

```json
{
    "success": "SkyCoMuS DRN parameters deleted successfully!"
}
```

### Data Structure

The `data` field in the POST request body must follow this structure:

- A dictionary where keys are strings representing period numbers.
- Each value is a list of sublists.
- Each sublist represents a layer, row, column, drain elevation, and conductance.

**Example:**

```json
{
    "period": [[layer, row, col, delev, cond], ... ],
    ...
}
```

### Example Requests

#### GET Request

```http
GET /api/linkAPIDRN/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPIDRN/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json

{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, 38, 4], [1, 1, 1, 37, 4]]
    }
}
```

#### DELETE Request

```http
DELETE /api/linkAPIDRN/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

____

## 14. SkyCoMuS EVT Parameters

### Endpoint: SkyCoMuS EVT Parameters

- **URL:** `/api/linkAPIEVT/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve **EVT (Evapotranspiration)** parameters for a specified SkyCoMuS model.
  - `POST`: Create or update EVT parameters for a specified SkyCoMuS model.
  - `DELETE`: Delete EVT parameters for a specified SkyCoMuS model.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its EVT parameters are not found.
- **Body:** JSON object containing EVT parameters.

**Example Response:**

```json
{
    "data": {
        "1": [[1, 1, 1, 20, 0.002, 5, 2], [1, 1, 2, 20, 0.002, 5, 2]]
    },
    "evt": 2,
    "num_seg": 20
}
```

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data` (JSON): EVT parameters in a nested dictionary format.
- `evt` (integer): EVT type (1 or 2).
- `num_seg` (integer): Number of segments (2 to 20).

**Example Request:**

```json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, 20, 0.002, 5, 2], [1, 1, 2, 20, 0.002, 5, 2]]
    },
    "evt": 2,
    "num_seg": 20
}
```

#### Response

- Status Code:
  - `201 CREATED` if EVT parameters are successfully created or updated.
  - `400 BAD REQUEST` if the request is malformed or required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its related data is not found.

**Body:**

- Success:

  ```json
  {
      "message": "SkyCoMuS EVT parameters saved successfully"
  }
  ```

  or

  ```json
  {
      "message": "SkyCoMuS EVT parameters updated successfully"
  }
  ```

- Error (if applicable): JSON object containing error details.

**Example Error Response:**

```json
{
    "error": "Invalid 'data' values: '1' must be a dictionary"
}
```

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `204 NO CONTENT` if EVT parameters are successfully deleted.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its EVT parameters are not found.

**Example Response:**

```json
{
    "success": "SkyCoMuS EVT parameters deleted successfully!"
}
```

### Data Structure

The `data` field in the POST request body must follow this structure:

- A dictionary where keys are strings representing period numbers.
- Each value is a list of sublists.
- Each sublist represents a layer, row, column and other parameters.

**Example:**

```json
{
    "period": [[layer, row, col, ETSURF, ETRATE, ETMXD, ETEXP], ... ],
    ...
}
```

### Example Requests

#### GET Request

```http
GET /api/linkAPIEVT/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPIEVT/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json

{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, 20, 0.002, 5, 2], [1, 1, 2, 20, 0.002, 5, 2]]
    },
    "evt": 2,
    "num_seg": 20
}
```

#### DELETE Request

```http
DELETE /api/linkAPIEVT/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

____

## 15. SkyCoMuS HFB Parameters

### Endpoint: SkyCoMuS HFB Parameters

- **URL:** `/api/linkAPIHFB/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve **HFB (Horizontal-Flow Barrier)** parameters for a specified SkyCoMuS model.
  - `POST`: Create or update HFB parameters for a specified SkyCoMuS model.
  - `DELETE`: Delete HFB parameters for a specified SkyCoMuS model.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its HFB parameters are not found.
- **Body:** JSON object containing HFB parameters.

**Example Response:**

```json
{
    "data": {
        "1": [[1, 1, 1, 2, 1E-06], [1, 2, 1, 3, 1E-06]]
    }
}
```

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data` (JSON): HFB parameters in a nested dictionary format.

**Example Request:**

```json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, 2, 1E-06], [1, 2, 1, 3, 1E-06]]
    }
}
```

#### Response

- Status Code:
  - `201 CREATED` if HFB parameters are successfully created or updated.
  - `400 BAD REQUEST` if the request is malformed or required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its related data is not found.

**Body:**

- Success:

  ```json
  {
      "message": "SkyCoMuS HFB parameters saved successfully"
  }
  ```

  or

  ```json
  {
      "message": "SkyCoMuS HFB parameters updated successfully"
  }
  ```

- Error (if applicable): JSON object containing error details.

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `204 NO CONTENT` if HFB parameters are successfully deleted.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its HFB parameters are not found.

**Example Response:**

```json
{
    "success": "SkyCoMuS HFB parameters deleted successfully!"
}
```

### Data Structure

The `data` field in the POST request body must follow this structure:

- A dictionary where keys represent layer numbers.
- Each value is a list of sublists.
- Each sublist represents a row1, column1, row2, col2 and HCDW.

**Example:**

```json
{
    "layer": [[row1, col1, row2, col2, HCDW], ... ],
     ...
}
```

### Example Requests

#### GET Request

```http
GET /api/linkAPIHFB/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPIHFB/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json

{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, 2, 1E-06], [1, 2, 1, 3, 1E-06]]
    }
}
```

#### DELETE Request

```http
DELETE /api/linkAPIHFB/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

## 16. SkyCoMuS RIV Parameters

### Endpoint: SkyCoMuS RIV Parameters

- **URL:** `/api/linkAPIRIV/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve RIV (River) parameters for a specified SkyCoMuS model.
  - `POST`: Create or update RIV parameters for a specified SkyCoMuS model.
  - `DELETE`: Delete RIV parameters for a specified SkyCoMuS model.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its RIV parameters are not found.
- **Body:** JSON object containing RIV parameters.

**Example Response:**

```json
{
    "data": {
        "1": [[1, 1, 1, 16, 16, 100, 15]]
    }
}
```

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data` (JSON): RIV parameters in a nested dictionary format.

**Example Request:**

```json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, 16, 16, 100, 15]]
    }
}
```

#### Response

- Status Code:
  - `201 CREATED` if RIV parameters are successfully created or updated.
  - `400 BAD REQUEST` if the request is malformed or required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its related data is not found.

**Body:**

- Success:

  ```json
  {
      "message": "SkyCoMuS RIV parameters saved successfully"
  }
  ```

  or

  ```json
  {
      "message": "SkyCoMuS RIV parameters updated successfully"
  }
  ```

- Error (if applicable): JSON object containing error details.

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `204 NO CONTENT` if RIV parameters are successfully deleted.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its RIV parameters are not found.

**Example Response:**

```json
{
    "success": "SkyCoMuS RIV parameters deleted successfully!"
}
```

### Data Structure

The `data` field in the POST request body must follow this structure:

- A dictionary where keys are strings representing period numbers.
- Each value is a list of sublists.
- Each sublist represents a layer, row, column and other parameters.

**Example:**

```json
{
    "period": [[layer, row, col, shead, ehead, cond, rivbtm], ... ],
     ...
}
```

### Example Requests

#### GET Request

```http
GET /api/linkAPIRIV/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPIRIV/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json

{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 1, 16, 16, 100, 15]]
    }
}
```

#### DELETE Request

```http
DELETE /api/linkAPIRIV/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

## 17. SkyCoMuS IBS Parameters

### Endpoint: SkyCoMuS IBS Parameters

- **URL:** `/api/linkAPIIBS/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve **IBS (Interbed Storage)** parameters for a specified SkyCoMuS model.
  - `POST`: Create or update IBS parameters for a specified SkyCoMuS model.
  - `DELETE`: Delete IBS parameters for a specified SkyCoMuS model.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its IBS parameters are not found.
- **Body:** JSON object containing IBS parameters.

**Example Response:**

```json
{
    "data": {
        "1": [[1, 1, 25, 0.5, 0.5, 0]]
    }
}
```

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data` (JSON): IBS parameters in a nested dictionary format.

**Example Request:**

```json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 25, 0.5, 0.5, 0]]
    }
}
```

#### Response

- Status Code:
  - `201 CREATED` if IBS parameters are successfully created or updated.
  - `400 BAD REQUEST` if the request is malformed or required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its related data is not found.

**Body:**

- Success:

  ```json
  {
      "message": "SkyCoMuS IBS parameters saved successfully"
  }
  ```

  or

  ```json
  {
      "message": "SkyCoMuS IBS parameters updated successfully"
  }
  ```

- Error (if applicable): JSON object containing error details.

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `204 NO CONTENT` if IBS parameters are successfully deleted.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its IBS parameters are not found.

**Example Response:**

```json
{
    "success": "SkyCoMuS IBS parameters deleted successfully!"
}
```

### Data Structure

The IBS parameters `data` field in the request body must follow this structure:

- A dictionary where keys represent the period numbers.
- Each value is a list containing information about the internal boundary source parameters.
  - The sublist should contain:
    - Row and column of the internal boundary source grid cell
    - Concentration, injection rate, discharge, decay rate, and decay sorption coefficient

**Example:**

```json
{
    "layer": [[row, col, hc, sfe, sfv, com], ... ],
     ...
}
```

### Example Requests

#### GET Request

```http
GET /api/linkAPIIBS/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPIIBS/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json

{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [[1, 1, 25, 0.5, 0.5, 0]]
    }
}
```

#### DELETE Request

```http
DELETE /api/linkAPIIBS/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

## 18. SkyCoMuS Stream Control Parameters

### Endpoint: SkyCoMuS Stream Control Parameters

- **URL:** `/api/linkAPISTR/ctrlpars/`
- **Allowed Methods:** `GET`, `POST`, `DELETE`
- Description:
  - `GET`: Retrieve stream control parameters for a specified SkyCoMuS model.
  - `POST`: Create or update stream control parameters for a specified SkyCoMuS model.
  - `DELETE`: Delete stream control parameters for a specified SkyCoMuS model.

### GET Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `200 OK` if successful.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its stream control parameters are not found.
- **Body:** JSON object containing stream control parameters.

**Example Response Body:**

```json
{
    "data": {
        "1": [0, 0, 0, 0, 0, 0, 0, 0, 0],
        "2": [0, 0, 0, 0, 0, 0, 0, 0, 0],
        "3": [0, 0, 0, 0, 0, 0, 0, 0, 0],
        "4": [0, 0, 0, 0, 0, 0, 0, 0, 0]
    }
}
```

### POST Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.
- `data` (JSON): Stream control parameters in a nested dictionary format.

**Example Request Body:**

```json
{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [0, 0, 0, 0, 0, 0, 0, 0, 0],
        "2": [0, 0, 0, 0, 0, 0, 0, 0, 0],
        "3": [0, 0, 0, 0, 0, 0, 0, 0, 0],
        "4": [0, 0, 0, 0, 0, 0, 0, 0, 0]
    }
}
```

#### Response

- Status Code:
  - `201 CREATED` if stream control parameters are successfully created or updated.
  - `400 BAD REQUEST` if the request is malformed or required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its related data is not found.

**Example Response Body:**

- Success:

  ```json
  {
      "message": "SkyCoMuS stream control parameters saved successfully"
  }
  ```

  or

  ```json
  {
      "message": "SkyCoMuS stream control parameters updated successfully"
  }
  ```

- Error (if applicable): JSON object containing error details.

### DELETE Request

#### Parameters

- `user_name` (string): User name associated with the SkyCoMuS model.
- `project_name` (string): Project name associated with the SkyCoMuS model.

#### Response

- Status Code:
  - `204 NO CONTENT` if stream control parameters are successfully deleted.
  - `400 BAD REQUEST` if the required parameters are missing.
  - `404 NOT FOUND` if the specified SkyCoMuS model or its stream control parameters are not found.

**Example Response:**

```json
{
    "success": "SkyCoMuS stream control parameters deleted successfully!"
}
```

### Data Structure

The stream control parameters `data` field in the request body must follow this structure:

- A dictionary where keys represent the period numbers.
- Each value is a list containing information about the stream control parameters. The sublist should contain the following parameters:
  1. `NEXTID` (Integer): Next downstream convergence unit's ID. If there is no downstream convergence unit, input 0.
  2. `NEXTAT` (Integer): Attribute of the next downstream convergence unit. 1 represents a river unit, and 2 represents a lake unit. If there is no downstream convergence unit, input 0.
  3. `DIVSID` (Integer): Dividing water source unit ID. If the unit does not divide from other units, input 0.
  4. `DIVSAT` (Integer): Attribute of the dividing water source unit. 1 represents a river unit, and 2 represents a lake unit. If the unit does not divide from other units, input 0.
  5. `DIVTPOPT` (Integer): Water division method. If `DIVSID` > 0, 1 represents division based on specified flow, 2 represents division based on the proportion of the terminal flow of the water source unit (only applicable when the water source unit is a river), and 3 represents automatic trial division based on the unit's water usage. If `DIVSID` = 0, 0 represents not using additional flow to meet artificial water demands, and 1 represents using additional flow.
  6. `WUTPOPT` (Integer): Water use method option of the river unit. 1 represents distributing water use according to the length of the river segment units, and 2 represents water use from the end river segment unit of the river unit.
  7. `WUREGID` (Integer): Water use zone ID corresponding to the river unit. If the river unit does not simulate the return of water use to the water use zone, input 0.
  8. `WUBKOPT` (Integer): Option to simulate water use return to the downstream discharge of the river unit. 0 represents not simulating, and 1 represents simulating.
  9. `DRNOPT` (Integer): Option to simulate regional drainage of the river unit. 0 represents not simulating, and 1 represents simulating.

**Example Request Body:**

```
{
    "data": {
        "1": [0, 0, 0, 0, 0, 0, 0, 0, 0],
        "2": [0, 0, 0, 0, 0, 0, 0, 0, 0],
        "3": [0, 0, 0, 0, 0, 0, 0, 0, 0],
        "4": [0, 0, 0, 0, 0, 0, 0, 0, 0]
    }
}
```

### Example Requests

#### GET Request

```http
GET /api/linkAPISTR/ctrlpars/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```

#### POST Request

```http
POST /api/linkAPISTR/ctrlpars/ HTTP/1.1
Host: http://127.0.0.1:8770
Content-Type: application/json

{
    "user_name": "wzj",
    "project_name": "test",
    "data": {
        "1": [3, 1, 0, 0, 0, 1, 0, 0, 0],
        "2": [3, 1, 0, 0, 0, 1, 0, 0, 0],
        "3": [5, 1, 0, 0, 0, 1, 0, 0, 0],
        "4": [5, 1, 0, 0, 0, 1, 0, 0, 0],
        "5": [1, 2, 0, 0, 0, 1, 0, 0, 0],
        "6": [0, 0, 0, 0, 0, 1, 0, 0, 0]
    }
}
```

#### DELETE Request

```http
DELETE /api/linkAPISTR/ctrlpars/?user_name=wzj&project_name=test HTTP/1.1
Host: http://127.0.0.1:8770
```
