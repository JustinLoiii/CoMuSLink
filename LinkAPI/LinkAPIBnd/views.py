from LinkAPIDis.models import LinkAPIDisModel, LinkAPICtrlParsModel, LinkAPIPeriodModel
from rest_framework import status
from rest_framework.response import Response
from rest_framework.views import APIView

from .models import LinkAPISHBModel, LinkAPIGHBModel, LinkAPIRCHModel, LinkAPIWELModel, LinkAPIDRNModel, LinkAPIEVTModel, \
    LinkAPIHFBModel, LinkAPIRIVModel, LinkAPIIBSModel, LinkAPISTRCtrlModel, LinkAPISTRPeriodModel, LinkAPISTRGridModel, \
    LinkAPISTRWaterUseModel, LinkAPISTRDrnModel, LinkAPIRESCtrlModel, LinkAPIRESPeriodModel, LinkAPIRESGridModel, \
    LinkAPILAKCtrlModel, LinkAPILAKPeriodModel, LinkAPILAKGridModel, LinkAPIREGModel, LinkAPISUBCtrlModel, LinkAPISUBMzModel, \
    LinkAPISUBNdbLyrModel, LinkAPISUBNdbGridModel, LinkAPISUBDbLyrModel, LinkAPISUBDbGridModel
from .recharge import expand_uniform_recharge
from .serializers import LinkAPISHBSerializer, LinkAPIGHBSerializer, LinkAPIRCHSerializer, LinkAPIWELSerializer, \
    LinkAPIDRNSerializer, LinkAPIEVTSerializer, LinkAPIHFBSerializer, LinkAPIRIVSerializer, LinkAPIIBSSerializer, \
    LinkAPISTRCtrlSerializer, LinkAPISTRPeriodSerializer, LinkAPISTRGridSerializer, LinkAPISTRWaterUseSerializer, \
    LinkAPISTRDrnSerializer, LinkAPIRESCtrlSerializer, LinkAPIRESPeriodSerializer, LinkAPIRESGridSerializer, \
    LinkAPILAKCtrlSerializer, LinkAPILAKPeriodSerializer, LinkAPILAKGridSerializer, LinkAPIREGSerializer, \
    LinkAPISUBCtrlSerializer, LinkAPISUBMzSerializer, LinkAPISUBNdbLyrSerializer, LinkAPISUBNdbGridSerializer, \
    LinkAPISUBDbLyrSerializer, LinkAPISUBDbGridSerializer


def validate_values(head, num_lyr, num_row, num_col, field_count, period_count):
    if not isinstance(head, dict):
        return f"'{head}' must be a dictionary"
    for key, value in head.items():
        try:
            key_int = int(key)
            if key_int < 1 or key_int > period_count:
                return f"Dict '{key}' is out of range (1-{period_count})"
        except ValueError:
            return f"Dict '{key}' is not an integer"

        if not isinstance(value, list):
            return f"Value for key '{key}' is not a list"
        for sublist in value:
            if not isinstance(sublist, list):
                return f"Sublist in value for key '{key}' is not a list"
            if len(sublist) != field_count:
                return f"Sublist in value for key '{key}' does not contain exactly '{field_count}' elements"
            layer, row, col, *_ = sublist
            if not (1 <= layer <= num_lyr):
                return f"Layer value {layer} in sublist for key '{key}' is out of range (1-{num_lyr})"
            if not (1 <= row <= num_row):
                return f"Row value {row} in sublist for key '{key}' is out of range (1-{num_row})"
            if not (1 <= col <= num_col):
                return f"Column value {col} in sublist for key '{key}' is out of range (1-{num_col})"
    return None


class LinkAPISHBView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            shb = LinkAPISHBModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPISHBSerializer(shb)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISHBModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its SHB parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPISHBSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                shb = LinkAPISHBModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPISHBSerializer(shb, data=request.data, partial=True)
                print(serializer)
            except LinkAPISHBModel.DoesNotExist:
                pass

            if serializer.is_valid():
                try:
                    period = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                    period_count = len(period.period.keys())
                except LinkAPIPeriodModel.DoesNotExist:
                    return Response({'error': 'LinkAPIPeriodModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    data = request.data.get('data')
                    data_error = validate_values(data, num_lyr, num_row, num_col, 5, period_count)
                    if data_error:
                        return Response({"error": f"Invalid 'data' values: {data_error}"},
                                        status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'shb' in locals():
                    message = 'SkyCoMuS SHB parameters updated successfully'
                else:
                    message = 'SkyCoMuS SHB parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except LinkAPIDisModel.DoesNotExist:
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            shb = LinkAPISHBModel.objects.get(linkapi_dis=linkapi_dis)
            shb.delete()
            return Response({'success': 'SkyCoMuS SHB parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISHBModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its SHB parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPIGHBView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            ghb = LinkAPIGHBModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIGHBSerializer(ghb)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIGHBModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its GHB parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIGHBSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                ghb = LinkAPIGHBModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIGHBSerializer(ghb, data=request.data, partial=True)
            except LinkAPIGHBModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    period = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                    period_count = len(period.period.keys())
                except LinkAPIPeriodModel.DoesNotExist:
                    return Response({'error': 'LinkAPIPeriodModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    data = request.data.get('data')
                    data_error = validate_values(data, num_lyr, num_row, num_col, 6, period_count)
                    if data_error:
                        return Response({"error": f"Invalid 'data' values: {data_error}"},
                                        status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'ghb' in locals():
                    message = 'SkyCoMuS GHB parameters updated successfully'
                else:
                    message = 'SkyCoMuS GHB parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')

        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            ghb = LinkAPIGHBModel.objects.get(linkapi_dis=linkapi_dis)
            ghb.delete()
            return Response({'success': 'SkyCoMuS GHB parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIGHBModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its GHB parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPIRCHView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            rch = LinkAPIRCHModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIRCHSerializer(rch)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIRCHModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its RCH parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        payload = request.data
        user_name = payload.get('user_name')
        project_name = payload.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            period = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
            ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)
        except LinkAPIPeriodModel.DoesNotExist:
            return Response({'error': 'Configure stress periods before recharge.'}, status=status.HTTP_404_NOT_FOUND)
        except LinkAPICtrlParsModel.DoesNotExist:
            return Response({'error': 'Configure solver controls before recharge.'}, status=status.HTTP_404_NOT_FOUND)

        dimensions = (ctrl_pars.num_layer, ctrl_pars.num_row, ctrl_pars.num_col)
        if "uniform" in payload:
            if "data" in payload:
                return Response({"error": "Specify either 'uniform' or 'data'."}, status=status.HTTP_400_BAD_REQUEST)
            try:
                values = expand_uniform_recharge(payload["uniform"], dimensions, period.period)
            except ValueError as error:
                return Response({"error": str(error)}, status=status.HTTP_400_BAD_REQUEST)
            payload = {**payload, "data": values}

        rch = LinkAPIRCHModel.objects.filter(linkapi_dis=linkapi_dis).first()
        serializer = LinkAPIRCHSerializer(rch, data=payload, partial=rch is not None)
        serializer.is_valid(raise_exception=True)
        if serializer.validated_data.get("rech", rch.rech if rch else 1) not in (1, 2):
            return Response({"error": "'rech' must be 1 or 2."}, status=status.HTTP_400_BAD_REQUEST)
        if "uniform" not in payload:
            data_error = validate_values(serializer.validated_data["data"], *dimensions, 4, len(period.period))
            if data_error:
                return Response({"error": f"Invalid 'data' values: {data_error}"}, status=status.HTTP_400_BAD_REQUEST)
        serializer.save(linkapi_dis=linkapi_dis)
        action = "updated" if rch else "saved"
        return Response({"message": f"SkyCoMuS RCH parameters {action} successfully"}, status=status.HTTP_201_CREATED)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            rch = LinkAPIRCHModel.objects.get(linkapi_dis=linkapi_dis)
            rch.delete()
            return Response({'success': 'SkyCoMuS RCH parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIRCHModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its RCH parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPIWELView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            wel = LinkAPIWELModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIWELSerializer(wel)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIWELModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its WEL parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIWELSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                wel = LinkAPIWELModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIWELSerializer(wel, data=request.data, partial=True)
            except LinkAPIWELModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    period = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                    period_count = len(period.period.keys())
                except LinkAPIPeriodModel.DoesNotExist:
                    return Response({'error': 'LinkAPIPeriodModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    data = request.data.get('data')
                    data_error = validate_values(data, num_lyr, num_row, num_col, 5, period_count)
                    if data_error:
                        return Response({"error": f"Invalid 'data' values: {data_error}"},
                                        status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'wel' in locals():
                    message = 'SkyCoMuS WEL parameters updated successfully'
                else:
                    message = 'SkyCoMuS WEL parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')

        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            wel = LinkAPIWELModel.objects.get(linkapi_dis=linkapi_dis)
            wel.delete()
            return Response({'success': 'SkyCoMuS WEL parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIWELModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its WEL parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPIDRNView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            drn = LinkAPIDRNModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIDRNSerializer(drn)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIDRNModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its DRN parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIDRNSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                drn = LinkAPIDRNModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIDRNSerializer(drn, data=request.data, partial=True)
            except LinkAPIDRNModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    period = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                    period_count = len(period.period.keys())
                except LinkAPIPeriodModel.DoesNotExist:
                    return Response({'error': 'LinkAPIPeriodModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    data = request.data.get('data')
                    data_error = validate_values(data, num_lyr, num_row, num_col, 5, period_count)
                    if data_error:
                        return Response({"error": f"Invalid 'data' values: {data_error}"},
                                        status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'drn' in locals():
                    message = 'SkyCoMuS DRN parameters updated successfully'
                else:
                    message = 'SkyCoMuS DRN parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            drn = LinkAPIDRNModel.objects.get(linkapi_dis=linkapi_dis)
            drn.delete()
            return Response({'success': 'SkyCoMuS DRN parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIDRNModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its DRN parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPIEVTView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            evt = LinkAPIEVTModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIEVTSerializer(evt)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIEVTModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its EVT parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIEVTSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                shb = LinkAPIEVTModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIEVTSerializer(shb, data=request.data, partial=True)
            except LinkAPIEVTModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    period = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                    period_count = len(period.period.keys())
                except LinkAPIPeriodModel.DoesNotExist:
                    return Response({'error': 'LinkAPIPeriodModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    data = request.data.get('data')
                    data_error = validate_values(data, num_lyr, num_row, num_col, 7, period_count)
                    if data_error:
                        return Response({"error": f"Invalid 'data' values: {data_error}"},
                                        status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'evt' in locals():
                    message = 'SkyCoMuS EVT parameters updated successfully'
                else:
                    message = 'SkyCoMuS EVT parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            evt = LinkAPIEVTModel.objects.get(linkapi_dis=linkapi_dis)
            evt.delete()
            return Response({'success': 'SkyCoMuS EVT parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIEVTModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its EVT parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPIHFBView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            hfb = LinkAPIHFBModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIHFBSerializer(hfb)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIHFBModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its HFB parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIHFBSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                hfb = LinkAPIHFBModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIHFBSerializer(hfb, data=request.data, partial=True)
            except LinkAPIHFBModel.DoesNotExist:
                pass
            if serializer.is_valid():
                def validate_hfb_data(hfb_data, num_lyr, num_row, num_col):
                    if not isinstance(hfb_data, dict):
                        return f"'hfb_data' must be a dictionary."

                    for layer, values in hfb_data.items():
                        try:
                            layer_int = int(layer)
                            if layer_int < 1 or layer_int > num_lyr:
                                return f"Layer keys in 'hfb_data' must be integers between 1 and {num_lyr}."
                        except ValueError:
                            return f"Layer keys in 'hfb_data' must be integers."

                        if not isinstance(values, list):
                            return f"Each value in 'hfb_data' must be a list of lists."

                        for sublist in values:
                            if not isinstance(sublist, list) or len(sublist) != 5:
                                return f"Each sublist in 'hfb_data' must contain exactly 5 elements."
                            irow1, icol1, irow2, icol2, _ = sublist
                            if not (
                                    1 <= irow1 <= num_row and 1 <= icol1 <= num_col and 1 <= irow2 <= num_row and 1 <= icol2 <= num_col):
                                return f"Grid values must be between 1 and the respective num_row ({num_row}) or num_col ({num_col})."
                            if not ((abs(irow1 - irow2) == 1 and icol1 == icol2) or (
                                    abs(icol1 - icol2) == 1 and irow1 == irow2)):
                                return f"Cells must be adjacent in the grid for layer {layer}."

                    return None

                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    hfb_data = request.data.get('data')

                    hfb_error = validate_hfb_data(hfb_data, num_lyr, num_row, num_col)
                    if hfb_error:
                        return Response({"error": f"Invalid 'hfb_data' values: {hfb_error}"},
                                        status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'hfb' in locals():
                    message = 'SkyCoMuS HFB parameters updated successfully'
                else:
                    message = 'SkyCoMuS HFB parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            hfb = LinkAPIHFBModel.objects.get(linkapi_dis=linkapi_dis)
            hfb.delete()
            return Response({'success': 'SkyCoMuS HFB parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIHFBModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its HFB parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPIRIVView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            riv = LinkAPIRIVModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIRIVSerializer(riv)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIRIVModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its RIV parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIRIVSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                shb = LinkAPIRIVModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIRIVSerializer(shb, data=request.data, partial=True)
            except LinkAPIRIVModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    period = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                    period_count = len(period.period.keys())
                except LinkAPIPeriodModel.DoesNotExist:
                    return Response({'error': 'LinkAPIPeriodModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    data = request.data.get('data')
                    data_error = validate_values(data, num_lyr, num_row, num_col, 7, period_count)
                    if data_error:
                        return Response({"error": f"Invalid 'data' values: {data_error}"},
                                        status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'riv' in locals():
                    message = 'SkyCoMuS RIV parameters updated successfully'
                else:
                    message = 'SkyCoMuS RIV parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            riv = LinkAPIRIVModel.objects.get(linkapi_dis=linkapi_dis)
            riv.delete()
            return Response({'success': 'SkyCoMuS RIV parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIRIVModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its RIV parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPIIBSView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            ibs = LinkAPIIBSModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIIBSSerializer(ibs)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIIBSModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its IBS parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIIBSSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                shb = LinkAPIIBSModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIIBSSerializer(shb, data=request.data, partial=True)
            except LinkAPIIBSModel.DoesNotExist:
                pass
            if serializer.is_valid():
                def validate_ibs_data(data, num_lyr, num_row, num_col):
                    if not isinstance(data, dict):
                        return "'data' must be a dictionary."

                    for layer, values in data.items():
                        try:
                            layer_int = int(layer)
                            if layer_int < 1 or layer_int > num_lyr:
                                return f"Layer keys in 'data' must be integers between 1 and {num_lyr}."
                        except ValueError:
                            return f"Layer keys in 'data' must be integers."

                        if not isinstance(values, list):
                            return f"Each value in 'data' must be a list of lists."

                        for sublist in values:
                            if not isinstance(sublist, list) or len(sublist) != 6:
                                return f"Each sublist in 'data' must contain exactly 6 elements."
                            if not all(isinstance(x, (int, float)) for x in sublist):
                                return f"All elements in each sublist in 'data' must be numbers."
                            irow, icol, *rest = sublist
                            if not (1 <= irow <= num_row and 1 <= icol <= num_col):
                                return f"Row and column values must be between 1 and the respective num_row ({num_row}) or num_col ({num_col})."

                    return None

                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    period = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                    period_count = len(period.period.keys())
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    data = request.data.get('data')
                    data_error = validate_ibs_data(data, num_lyr, num_row, num_col)
                    if data_error:
                        return Response({"error": f"Invalid 'data' values: {data_error}"},
                                        status=status.HTTP_400_BAD_REQUEST)


                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)

                serializer.save(linkapi_dis=linkapi_dis)
                if 'ibs' in locals():
                    message = 'SkyCoMuS IBS parameters updated successfully'
                else:
                    message = 'SkyCoMuS IBS parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            ibs = LinkAPIIBSModel.objects.get(linkapi_dis=linkapi_dis)
            ibs.delete()
            return Response({'success': 'SkyCoMuS IBS parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIIBSModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its IBS parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPISTRCtrlView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            str_ctrl = LinkAPISTRCtrlModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPISTRCtrlSerializer(str_ctrl)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISTRCtrlModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its stream control parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPISTRCtrlSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                str_ctrl = LinkAPISTRCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPISTRCtrlSerializer(str_ctrl, data=request.data, partial=True)
            except LinkAPISTRCtrlModel.DoesNotExist:
                pass
            if serializer.is_valid():
                serializer.save(linkapi_dis=linkapi_dis)
                if 'str_ctrl' in locals():
                    message = 'SkyCoMuS stream control parameters updated successfully'
                else:
                    message = 'SkyCoMuS stream control parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            str_ctrl = LinkAPISTRCtrlModel.objects.get(linkapi_dis=linkapi_dis)
            str_ctrl.delete()
            return Response({'success': 'SkyCoMuS stream control parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISTRCtrlModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its stream control parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPISTRPeriodView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            str_period = LinkAPISTRPeriodModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPISTRPeriodSerializer(str_period)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISTRPeriodModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its stream period parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPISTRPeriodSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                str_period = LinkAPISTRPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPISTRPeriodSerializer(str_period, data=request.data, partial=True)
            except LinkAPISTRPeriodModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    period = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                    period_count = len(period.period.keys())
                except LinkAPIPeriodModel.DoesNotExist:
                    return Response({'error': 'LinkAPIPeriodModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                try:
                    str_ctrl_pars = LinkAPISTRCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                    str_count = len(str_ctrl_pars.data.keys())
                except LinkAPISTRCtrlModel.DoesNotExist:
                    return Response({'error': 'LinkAPISTRCtrlModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                data = request.data.get('data')
                if not isinstance(data, dict):
                    return Response({'error': "The 'data' field must be a dictionary."},
                                    status=status.HTTP_400_BAD_REQUEST)
                for outer_key in data.keys():
                    if not (outer_key.isdigit() and 1 <= int(outer_key) <= str_count):
                        return Response(
                            {
                                'error': f"Each key in the outer dictionary must be a string representing an integer between 1 and {str_count}."},
                            status=status.HTTP_400_BAD_REQUEST)
                for outer_key, inner_dict in data.items():
                    if not isinstance(inner_dict, dict):
                        return Response(
                            {'error': f"The value for key '{outer_key}' must be a dictionary."},
                            status=status.HTTP_400_BAD_REQUEST)
                    for inner_key, value in inner_dict.items():
                        if not (inner_key.isdigit() and 1 <= int(inner_key) <= period_count):
                            return Response(
                                {
                                    'error': f"Each key in the inner dictionary for key '{outer_key}' must be a string representing an integer between 1 and {period_count}."},
                                status=status.HTTP_400_BAD_REQUEST)
                        if not (isinstance(value, list) and len(value) == 12 and all(
                                isinstance(x, (int, float)) for x in value)):
                            return Response(
                                {
                                    'error': f"The value for key '{inner_key}' in the inner dictionary for key '{outer_key}' must be a list of 12 numbers."},
                                status=status.HTTP_400_BAD_REQUEST)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'str_period' in locals():
                    message = 'SkyCoMuS stream period parameters updated successfully'
                else:
                    message = 'SkyCoMuS stream period parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            str_period = LinkAPISTRPeriodModel.objects.get(linkapi_dis=linkapi_dis)
            str_period.delete()
            return Response({'success': 'SkyCoMuS stream period parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISTRPeriodModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its stream period parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPISTRGridView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            str_grid = LinkAPISTRGridModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPISTRGridSerializer(str_grid)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISTRGridModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its stream grid parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPISTRGridSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                str_grid = LinkAPISTRGridModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPISTRGridSerializer(str_grid, data=request.data, partial=True)
            except LinkAPISTRGridModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    str_ctrl_pars = LinkAPISTRCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                    str_count = len(str_ctrl_pars.data.keys())
                except LinkAPISTRCtrlModel.DoesNotExist:
                    return Response({'error': 'LinkAPISTRCtrlModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_400_BAD_REQUEST)
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    data = request.data.get('data')
                    data_error = validate_values(data, num_lyr, num_row, num_col, 13, str_count)
                    if data_error:
                        return Response({"error": f"Invalid 'data' values: {data_error}"},
                                        status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'str_grid' in locals():
                    message = 'SkyCoMuS stream grid parameters updated successfully'
                else:
                    message = 'SkyCoMuS stream grid parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            str_grid = LinkAPISTRGridModel.objects.get(linkapi_dis=linkapi_dis)
            str_grid.delete()
            return Response({'success': 'SkyCoMuS stream grid parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISTRGridModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its stream grid parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPISTRWaterUseView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            str_water_use = LinkAPISTRWaterUseModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPISTRWaterUseSerializer(str_water_use)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISTRWaterUseModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its stream water use parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPISTRWaterUseSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                str_water_use = LinkAPISTRWaterUseModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPISTRWaterUseSerializer(str_water_use, data=request.data, partial=True)
            except LinkAPISTRWaterUseModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    data = request.data.get('data')
                    if not isinstance(data, dict):
                        return Response({'error': "The 'data' field must be a dictionary."},
                                        status=status.HTTP_400_BAD_REQUEST)
                    for key in data.keys():
                        if not (key.isdigit() and 1 <= int(key) <= num_lyr):
                            return Response(
                                {
                                    'error': f"Each key in 'data' must be a string representing an integer between 1 and {num_lyr}."},
                                status=status.HTTP_400_BAD_REQUEST)
                    for key, value in data.items():
                        if not (isinstance(value, list) and all(
                                isinstance(item, list) and len(item) == 4 for item in value)):
                            return Response(
                                {
                                    'error': f"The value for key '{key}' must be a list of lists, each containing exactly 4 elements."},
                                status=status.HTTP_400_BAD_REQUEST)
                        for item in value:
                            if not (1 <= item[0] <= num_row):
                                return Response(
                                    {
                                        'error': f"The first element in each sublist for key '{key}' must be an integer between 1 and {num_row}."},
                                    status=status.HTTP_400_BAD_REQUEST)
                            if not (1 <= item[1] <= num_col):
                                return Response(
                                    {
                                        'error': f"The second element in each sublist for key '{key}' must be an integer between 1 and {num_col}."},
                                    status=status.HTTP_400_BAD_REQUEST)
                            if not all(isinstance(x, (int, float)) for x in item):
                                return Response(
                                    {
                                        'error': f"All elements in each sublist for key '{key}' must be integers or floats."},
                                    status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'str_water_use' in locals():
                    message = 'SkyCoMuS stream water use parameters updated successfully'
                else:
                    message = 'SkyCoMuS stream water use parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            str_water_use = LinkAPISTRWaterUseModel.objects.get(linkapi_dis=linkapi_dis)
            str_water_use.delete()
            return Response({'success': 'SkyCoMuS stream water use parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISTRWaterUseModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its stream water use parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPISTRDrnView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            str_drn = LinkAPISTRDrnModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPISTRDrnSerializer(str_drn)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISTRDrnModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its stream drainage parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPISTRDrnSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                str_drn = LinkAPISTRDrnModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPISTRDrnSerializer(str_drn, data=request.data, partial=True)
            except LinkAPISTRDrnModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    data = request.data.get('data')
                    if not isinstance(data, dict):
                        return Response({'error': "The 'data' field must be a dictionary."},
                                        status=status.HTTP_400_BAD_REQUEST)
                    for key in data.keys():
                        if not (key.isdigit() and 1 <= int(key) <= num_lyr):
                            return Response(
                                {
                                    'error': f"Each key in 'data' must be a string representing an integer between 1 and {num_lyr}."},
                                status=status.HTTP_400_BAD_REQUEST)
                    for key, value in data.items():
                        if not (isinstance(value, list) and all(
                                isinstance(item, list) and len(item) == 5 for item in value)):
                            return Response(
                                {
                                    'error': f"The value for key '{key}' must be a list of lists, each containing exactly 5 elements."},
                                status=status.HTTP_400_BAD_REQUEST)
                        for item in value:
                            if not (1 <= item[0] <= num_row):
                                return Response(
                                    {
                                        'error': f"The first element in each sublist for key '{key}' must be an integer between 1 and {num_row}."},
                                    status=status.HTTP_400_BAD_REQUEST)
                            if not (1 <= item[1] <= num_col):
                                return Response(
                                    {
                                        'error': f"The second element in each sublist for key '{key}' must be an integer between 1 and {num_col}."},
                                    status=status.HTTP_400_BAD_REQUEST)
                            if not all(isinstance(x, (int, float)) for x in item):
                                return Response(
                                    {
                                        'error': f"All elements in each sublist for key '{key}' must be integers or floats."},
                                    status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'str_drn' in locals():
                    message = 'SkyCoMuS stream drainage parameters updated successfully'
                else:
                    message = 'SkyCoMuS stream drainage parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            str_drn = LinkAPISTRDrnModel.objects.get(linkapi_dis=linkapi_dis)
            str_drn.delete()
            return Response({'success': 'SkyCoMuS stream drainage parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISTRDrnModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its stream drainage parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPIRESCtrlView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            res_ctrl = LinkAPIRESCtrlModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIRESCtrlSerializer(res_ctrl)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIRESCtrlModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its reservoir control parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIRESCtrlSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                res_ctrl = LinkAPIRESCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIRESCtrlSerializer(res_ctrl, data=request.data, partial=True)
            except LinkAPIRESCtrlModel.DoesNotExist:
                pass
            if serializer.is_valid():
                serializer.save(linkapi_dis=linkapi_dis)
                if 'res_ctrl' in locals():
                    message = 'SkyCoMuS reservoir control parameters updated successfully'
                else:
                    message = 'SkyCoMuS reservoir control parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPIRESPeriodView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            res_period = LinkAPIRESPeriodModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIRESPeriodSerializer(res_period)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIRESPeriodModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its reservoir period parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIRESPeriodSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                res_period = LinkAPIRESPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIRESPeriodSerializer(res_period, data=request.data, partial=True)
            except LinkAPIRESPeriodModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    period = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                    period_count = len(period.period.keys())
                except LinkAPIPeriodModel.DoesNotExist:
                    return Response({'error': 'LinkAPIPeriodModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                try:
                    res_ctrl_pars = LinkAPIRESCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                    res_count = len(res_ctrl_pars.data.keys())
                except LinkAPIRESCtrlModel.DoesNotExist:
                    return Response({'error': 'LinkAPIRESCtrlModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                data = request.data.get('data')
                if not isinstance(data, dict):
                    return Response({'error': "The 'data' field must be a dictionary."},
                                    status=status.HTTP_400_BAD_REQUEST)
                for outer_key in data.keys():
                    if not (outer_key.isdigit() and 1 <= int(outer_key) <= res_count):
                        return Response(
                            {
                                'error': f"Each key in the outer dictionary must be a string representing an integer between 1 and {res_count}."},
                            status=status.HTTP_400_BAD_REQUEST)
                for outer_key, inner_dict in data.items():
                    if not isinstance(inner_dict, dict):
                        return Response(
                            {'error': f"The value for key '{outer_key}' must be a dictionary."},
                            status=status.HTTP_400_BAD_REQUEST)
                    for inner_key, value in inner_dict.items():
                        if not (inner_key.isdigit() and 1 <= int(inner_key) <= period_count):
                            return Response(
                                {
                                    'error': f"Each key in the inner dictionary for key '{outer_key}' must be a string representing an integer between 1 and {period_count}."},
                                status=status.HTTP_400_BAD_REQUEST)
                        if not (isinstance(value, list) and len(value) == 4 and all(
                                isinstance(x, (int, float)) for x in value)):
                            return Response(
                                {
                                    'error': f"The value for key '{inner_key}' in the inner dictionary for key '{outer_key}' must be a list of 4 numbers."},
                                status=status.HTTP_400_BAD_REQUEST)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'res_period' in locals():
                    message = 'SkyCoMuS reservoir period parameters updated successfully'
                else:
                    message = 'SkyCoMuS reservoir period parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPIRESGridView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            res_grid = LinkAPIRESGridModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIRESGridSerializer(res_grid)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIRESGridModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its reservoir grid parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIRESGridSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                res_grid = LinkAPIRESGridModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIRESGridSerializer(res_grid, data=request.data, partial=True)
            except LinkAPIRESGridModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    res_ctrl_pars = LinkAPIRESCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                    res_count = len(res_ctrl_pars.data.keys())
                except LinkAPIRESCtrlModel.DoesNotExist:
                    return Response({'error': 'LinkAPIRESCtrlModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_400_BAD_REQUEST)
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    data = request.data.get('data')
                    data_error = validate_values(data, num_lyr, num_row, num_col, 6, res_count)
                    if data_error:
                        return Response({"error": f"Invalid 'data' values: {data_error}"},
                                        status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)

                serializer.save(linkapi_dis=linkapi_dis)
                if 'res_grid' in locals():
                    message = 'SkyCoMuS reservoir grid parameters updated successfully'
                else:
                    message = 'SkyCoMuS reservoir grid parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPILAKCtrlView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            lak_ctrl = LinkAPILAKCtrlModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPILAKCtrlSerializer(lak_ctrl)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPILAKCtrlModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its lake control parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPILAKCtrlSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                lak_ctrl = LinkAPILAKCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPILAKCtrlSerializer(lak_ctrl, data=request.data, partial=True)
            except LinkAPILAKCtrlModel.DoesNotExist:
                pass
            if serializer.is_valid():
                serializer.save(linkapi_dis=linkapi_dis)
                if 'lak_ctrl' in locals():
                    message = 'SkyCoMuS lake control parameters updated successfully'
                else:
                    message = 'SkyCoMuS lake control parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPILAKPeriodView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            lak_period = LinkAPILAKPeriodModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPILAKPeriodSerializer(lak_period)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPILAKPeriodModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its lake period parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                lak_period = LinkAPILAKPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPILAKPeriodSerializer(lak_period, data=request.data, partial=True)
            except LinkAPILAKPeriodModel.DoesNotExist:
                serializer = LinkAPILAKPeriodSerializer(data=request.data)

            if serializer.is_valid():
                try:
                    period = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                    period_count = len(period.period.keys())
                except LinkAPIPeriodModel.DoesNotExist:
                    return Response({'error': 'LinkAPIPeriodModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                try:
                    lak_ctrl_pars = LinkAPILAKCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                    lak_count = len(lak_ctrl_pars.data.keys())
                except LinkAPILAKCtrlModel.DoesNotExist:
                    return Response({'error': 'LinkAPILAKCtrlModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                data = request.data.get('data')
                if not isinstance(data, dict):
                    return Response({'error': "The 'data' field must be a dictionary."},
                                    status=status.HTTP_400_BAD_REQUEST)
                for outer_key in data.keys():
                    if not (outer_key.isdigit() and 1 <= int(outer_key) <= lak_count):
                        return Response(
                            {
                                'error': f"Each key in the outer dictionary must be a string representing an integer between 1 and {lak_count}."},
                            status=status.HTTP_400_BAD_REQUEST)
                for outer_key, inner_dict in data.items():
                    if not isinstance(inner_dict, dict):
                        return Response(
                            {'error': f"The value for key '{outer_key}' must be a dictionary."},
                            status=status.HTTP_400_BAD_REQUEST)
                    for inner_key, value in inner_dict.items():
                        if not (inner_key.isdigit() and 1 <= int(inner_key) <= period_count):
                            return Response(
                                {
                                    'error': f"Each key in the inner dictionary for key '{outer_key}' must be a string representing an integer between 1 and {period_count}."},
                                status=status.HTTP_400_BAD_REQUEST)
                        if not (isinstance(value, list) and len(value) == 8 and all(
                                isinstance(x, (int, float)) for x in value)):
                            return Response(
                                {
                                    'error': f"The value for key '{inner_key}' in the inner dictionary for key '{outer_key}' must be a list of 8 numbers."},
                                status=status.HTTP_400_BAD_REQUEST)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'lak_period' in locals():
                    message = 'SkyCoMuS lake period parameters updated successfully'
                else:
                    message = 'SkyCoMuS lake period parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except LinkAPIDisModel.DoesNotExist:
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPILAKGridView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            lak_grid = LinkAPILAKGridModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPILAKGridSerializer(lak_grid)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPILAKGridModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its lake grid parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPILAKGridSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                lak_grid = LinkAPILAKGridModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPILAKGridSerializer(lak_grid, data=request.data, partial=True)
            except LinkAPILAKGridModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    lak_ctrl_pars = LinkAPILAKCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                    lak_count = len(lak_ctrl_pars.data.keys())
                except LinkAPILAKCtrlModel.DoesNotExist:
                    return Response({'error': 'LinkAPILAKCtrlModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    data = request.data.get('data')
                    data_error = validate_values(data, num_lyr, num_row, num_col, 8, lak_count)
                    if data_error:
                        return Response({"error": f"Invalid 'data' values: {data_error}"},
                                        status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)

                serializer.save(linkapi_dis=linkapi_dis)
                if 'lak_grid' in locals():
                    message = 'SkyCoMuS lake grid parameters updated successfully'
                else:
                    message = 'SkyCoMuS lake grid parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPIREGView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            reg = LinkAPIREGModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIREGSerializer(reg)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIREGModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its zone budget parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIREGSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                reg = LinkAPIREGModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIREGSerializer(reg, data=request.data, partial=True)
            except LinkAPIREGModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    data = request.data.get('data')
                    for key, sub_dict in data.items():
                        if not isinstance(sub_dict, dict):
                            return Response({'error': f"The value for '{key}' must be a dictionary."},
                                            status=status.HTTP_400_BAD_REQUEST)
                        for sub_key, sub_value in sub_dict.items():
                            if not isinstance(sub_value, list):
                                return Response({'error': f"The value for '{sub_key}' must be a list of lists."},
                                                status=status.HTTP_400_BAD_REQUEST)
                            for item in sub_value:
                                if not (isinstance(item, list) and len(item) == 3):
                                    return Response(
                                        {'error': f"Each item in '{sub_key}' must be a list of three elements."},
                                        status=status.HTTP_400_BAD_REQUEST)
                                if not (1 <= item[0] <= num_lyr and 1 <= item[1] <= num_row and 1 <= item[
                                    2] <= num_col):
                                    return Response({'error': f"Elements in '{sub_key}' must be within valid range: "
                                                              f"1 <= lyr <= {num_lyr}, 1 <= row <= {num_row}, 1 <= col <= {num_col}."},
                                                    status=status.HTTP_400_BAD_REQUEST)
                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'reg' in locals():
                    message = 'SkyCoMuS zone budget parameters updated successfully'
                else:
                    message = 'SkyCoMuS zone budget parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPISUBCtrlView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            sub_ctrl = LinkAPISUBCtrlModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPISUBCtrlSerializer(sub_ctrl)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISUBCtrlModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its subsidence control parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPISUBCtrlSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                sub_ctrl = LinkAPISUBCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPISUBCtrlSerializer(sub_ctrl, data=request.data, partial=True)
            except LinkAPISUBCtrlModel.DoesNotExist:
                pass
            if serializer.is_valid():
                serializer.save(linkapi_dis=linkapi_dis)
                if 'sub_ctrl' in locals():
                    message = 'SkyCoMuS subsidence control parameters updated successfully'
                else:
                    message = 'SkyCoMuS subsidence control parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPISUBMzView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            sub_mz = LinkAPISUBMzModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPISUBMzSerializer(sub_mz)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISUBMzModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its subsidence mz parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPISUBMzSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                sub_mz = LinkAPISUBMzModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPISUBMzSerializer(sub_mz, data=request.data, partial=True)
            except LinkAPISUBMzModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    sub_ctrl_pars = LinkAPISUBCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                    mz_count = sub_ctrl_pars.num_mz
                    data = request.data.get('data')
                    if not isinstance(data, dict):
                        return Response({'error': "The 'data' field must be a dictionary."},
                                        status=status.HTTP_400_BAD_REQUEST)
                    for i in range(1, mz_count + 1):
                        key = str(i)
                        if key not in data:
                            return Response({'error': f"The 'data' field must include keys from '1' to '{mz_count}'."},
                                            status=status.HTTP_400_BAD_REQUEST)
                        value = data[key]
                        if not (isinstance(value, list) and len(value) == 3 and all(
                                isinstance(x, (int, float)) for x in value)):
                            return Response(
                                {'error': f"The value for key '{key}' must be a list of three numeric values."},
                                status=status.HTTP_400_BAD_REQUEST)
                except LinkAPISUBCtrlModel.DoesNotExist:
                    return Response({'error': 'LinkAPISUBCtrlModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'sub_mz' in locals():
                    message = 'SkyCoMuS subsidence mz parameters updated successfully'
                else:
                    message = 'SkyCoMuS subsidence mz parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPISUBNdbLyrView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            sub_ndb_lyr = LinkAPISUBNdbLyrModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPISUBNdbLyrSerializer(sub_ndb_lyr)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISUBNdbLyrModel.DoesNotExist):
            return Response(
                {'error': 'This SkyCoMuS model or its subsidence no delay interbeds layer parameters not found'},
                status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)

        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                sub_ndb_lyr = LinkAPISUBNdbLyrModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPISUBNdbLyrSerializer(sub_ndb_lyr, data=request.data, partial=True)
            except LinkAPISUBNdbLyrModel.DoesNotExist:
                serializer = LinkAPISUBNdbLyrSerializer(data=request.data)

            if serializer.is_valid():
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)

                try:
                    sub_ctrl_pars = LinkAPISUBCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                    ndb_lyr_count = sub_ctrl_pars.num_ndb
                    data = request.data.get('data')
                    if not isinstance(data, dict):
                        return Response({'error': "The 'data' field must be a dictionary."},
                                        status=status.HTTP_400_BAD_REQUEST)
                    expected_keys = {str(i) for i in range(1, ndb_lyr_count + 1)}
                    actual_keys = set(data.keys())
                    if expected_keys != actual_keys:
                        return Response({'error': f"The 'data' field must include keys from '1' to '{ndb_lyr_count}'."},
                                        status=status.HTTP_400_BAD_REQUEST)
                    for key, value in data.items():
                        if not (isinstance(value, int) and 1 <= value <= num_lyr):
                            return Response(
                                {'error': f"The value for key '{key}' must be an integer between 1 and {num_lyr}."},
                                status=status.HTTP_400_BAD_REQUEST)
                except LinkAPISUBCtrlModel.DoesNotExist:
                    return Response({'error': 'LinkAPISUBCtrlModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'sub_ndb_lyr' in locals():
                    message = 'SkyCoMuS subsidence no delay interbeds layer parameters updated successfully'
                else:
                    message = 'SkyCoMuS subsidence no delay interbeds layer parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except LinkAPIDisModel.DoesNotExist:
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPISUBNdbGridView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            sub_ndb_grid = LinkAPISUBNdbGridModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPISUBNdbGridSerializer(sub_ndb_grid)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISUBNdbGridModel.DoesNotExist):
            return Response(
                {'error': 'This SkyCoMuS model or its subsidence no delay interbeds grid parameters not found'},
                status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)

        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                sub_ndb_grid = LinkAPISUBNdbGridModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPISUBNdbGridSerializer(sub_ndb_grid, data=request.data, partial=True)
            except LinkAPISUBNdbGridModel.DoesNotExist:
                serializer = LinkAPISUBNdbGridSerializer(data=request.data)

            if serializer.is_valid():
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)

                try:
                    sub_ctrl_pars = LinkAPISUBCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                    ndb_lyr_count = sub_ctrl_pars.num_ndb
                    data = request.data.get('data')
                    if not isinstance(data, dict):
                        return Response({'error': "The 'data' field must be a dictionary."},
                                        status=status.HTTP_400_BAD_REQUEST)
                    for key in data.keys():
                        if not (key.isdigit() and 1 <= int(key) <= ndb_lyr_count):
                            return Response(
                                {
                                    'error': f"Each key in 'data' must be a string representing an integer between 1 and {ndb_lyr_count}."},
                                status=status.HTTP_400_BAD_REQUEST)
                    for key, value in data.items():
                        if not (isinstance(value, list) and all(
                                isinstance(item, list) and len(item) == 6 for item in value)):
                            return Response(
                                {
                                    'error': f"The value for key '{key}' must be a list of lists, each containing exactly 6 elements."},
                                status=status.HTTP_400_BAD_REQUEST)
                        for item in value:
                            if not (1 <= item[0] <= num_row):
                                return Response(
                                    {
                                        'error': f"The first element in each sublist for key '{key}' must be an integer between 1 and {num_row}."},
                                    status=status.HTTP_400_BAD_REQUEST)
                            if not (1 <= item[1] <= num_col):
                                return Response(
                                    {
                                        'error': f"The second element in each sublist for key '{key}' must be an integer between 1 and {num_col}."},
                                    status=status.HTTP_400_BAD_REQUEST)
                            if not all(isinstance(x, (int, float)) for x in item):
                                return Response(
                                    {
                                        'error': f"All elements in each sublist for key '{key}' must be integers or floats."},
                                    status=status.HTTP_400_BAD_REQUEST)
                except LinkAPISUBCtrlModel.DoesNotExist:
                    return Response({'error': 'LinkAPISUBCtrlModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)

                serializer.save(linkapi_dis=linkapi_dis)
                if 'sub_ndb_grid' in locals():
                    message = 'SkyCoMuS subsidence no delay interbeds grid parameters updated successfully'
                else:
                    message = 'SkyCoMuS subsidence no delay interbeds grid parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except LinkAPIDisModel.DoesNotExist:
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPISUBDbLyrView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            sub_db_lyr = LinkAPISUBDbLyrModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPISUBDbLyrSerializer(sub_db_lyr)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISUBDbLyrModel.DoesNotExist):
            return Response(
                {'error': 'This SkyCoMuS model or its subsidence delay interbeds layer parameters not found'},
                status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPISUBDbLyrSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                sub_db_lyr = LinkAPISUBDbLyrModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPISUBDbLyrSerializer(sub_db_lyr, data=request.data, partial=True)
            except LinkAPISUBDbLyrModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_lyr = ctrl_pars.num_layer
                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)

                try:
                    sub_ctrl_pars = LinkAPISUBCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                    db_lyr_count = sub_ctrl_pars.num_db
                    data = request.data.get('data')
                    if not isinstance(data, dict):
                        return Response({'error': "The 'data' field must be a dictionary."},
                                        status=status.HTTP_400_BAD_REQUEST)
                    expected_keys = {str(i) for i in range(1, db_lyr_count + 1)}
                    actual_keys = set(data.keys())
                    if expected_keys != actual_keys:
                        return Response({'error': f"The 'data' field must include keys from '1' to '{db_lyr_count}'."},
                                        status=status.HTTP_400_BAD_REQUEST)
                    for key, value in data.items():
                        if not (isinstance(value, int) and 1 <= value <= num_lyr):
                            return Response(
                                {'error': f"The value for key '{key}' must be an integer between 1 and {num_lyr}."},
                                status=status.HTTP_400_BAD_REQUEST)
                except LinkAPISUBCtrlModel.DoesNotExist:
                    return Response({'error': 'LinkAPISUBCtrlModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'sub_db_lyr' in locals():
                    message = 'SkyCoMuS subsidence delay interbeds layer parameters updated successfully'
                else:
                    message = 'SkyCoMuS subsidence delay interbeds layer parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPISUBDbGridView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            sub_db_grid = LinkAPISUBDbGridModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPISUBDbGridSerializer(sub_db_grid)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISUBDbGridModel.DoesNotExist):
            return Response(
                {'error': 'This SkyCoMuS model or its subsidence delay interbeds grid parameters not found'},
                status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPISUBDbGridSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                sub_db_grid = LinkAPISUBDbGridModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPISUBDbGridSerializer(sub_db_grid, data=request.data, partial=True)
            except LinkAPISUBDbGridModel.DoesNotExist:
                pass
            if serializer.is_valid():
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                try:
                    sub_ctrl_pars = LinkAPISUBCtrlModel.objects.get(linkapi_dis=linkapi_dis)
                    db_lyr_count = sub_ctrl_pars.num_db
                    data = request.data.get('data')
                    if not isinstance(data, dict):
                        return Response({'error': "The 'data' field must be a dictionary."},
                                        status=status.HTTP_400_BAD_REQUEST)
                    for key in data.keys():
                        if not (key.isdigit() and 1 <= int(key) <= db_lyr_count):
                            return Response(
                                {
                                    'error': f"Each key in 'data' must be a string representing an integer between 1 and {db_lyr_count}."},
                                status=status.HTTP_400_BAD_REQUEST)
                    for key, value in data.items():
                        if not (isinstance(value, list) and all(
                                isinstance(item, list) and len(item) == 8 for item in value)):
                            return Response(
                                {
                                    'error': f"The value for key '{key}' must be a list of lists, each containing exactly 8 elements."},
                                status=status.HTTP_400_BAD_REQUEST)
                        for item in value:
                            if not (1 <= item[0] <= num_row):
                                return Response(
                                    {
                                        'error': f"The first element in each sublist for key '{key}' must be an integer between 1 and {num_row}."},
                                    status=status.HTTP_400_BAD_REQUEST)
                            if not (1 <= item[1] <= num_col):
                                return Response(
                                    {
                                        'error': f"The second element in each sublist for key '{key}' must be an integer between 1 and {num_col}."},
                                    status=status.HTTP_400_BAD_REQUEST)
                            if not all(isinstance(x, (int, float)) for x in item):
                                return Response(
                                    {
                                        'error': f"All elements in each sublist for key '{key}' must be integers or floats."},
                                    status=status.HTTP_400_BAD_REQUEST)
                except LinkAPISUBCtrlModel.DoesNotExist:
                    return Response({'error': 'LinkAPISUBCtrlModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)
                serializer.save(linkapi_dis=linkapi_dis)
                if 'sub_db_grid' in locals():
                    message = 'SkyCoMuS subsidence delay interbeds grid parameters updated successfully'
                else:
                    message = 'SkyCoMuS subsidence delay interbeds grid parameters saved successfully'
                return Response({'message': message}, status=status.HTTP_201_CREATED)
            else:
                return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)
        except (LinkAPIDisModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)
