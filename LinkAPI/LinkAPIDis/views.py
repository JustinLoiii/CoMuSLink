from rest_framework import status
from rest_framework.generics import get_object_or_404
from rest_framework.response import Response
from rest_framework.views import APIView

from .models import LinkAPIDisModel, LinkAPICtrlParsModel, LinkAPIOutParsModel, LinkAPISpaceModel, LinkAPILpfPropModel, \
    LinkAPIBcfPropModel, LinkAPIGridParsModel, LinkAPIPeriodModel
from .serializers import LinkAPIModelSerializer, LinkAPICtrlParsSerializer, LinkAPIOutParsSerializer, LinkAPISpaceSerializer, \
    LinkAPILpfPropSerializer, LinkAPIBcfPropSerializer, LinkAPIGridParsSerializer, LinkAPIPeriodSerializer


class LinkAPIModelView(APIView):
    def post(self, request):
        serializer = LinkAPIModelSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')

        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        if serializer.is_valid():
            serializer.save()
            return Response({'success': 'SkyCoMuS Model Created Successfully!'}, status=status.HTTP_201_CREATED)
        else:
            return Response(serializer.errors, status=status.HTTP_400_BAD_REQUEST)

    def delete(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')

        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            linkapi_dis.delete()
            return Response({'success': 'SkyCoMuS Model Deleted Successfully!'}, status=status.HTTP_204_NO_CONTENT)
        except LinkAPIDisModel.DoesNotExist:
            return Response({'error': 'SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPICtrlParsView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPICtrlParsSerializer(ctrl_pars)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPICtrlParsModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its control parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPICtrlParsSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')

        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                ctrl = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPICtrlParsSerializer(ctrl, data=request.data, partial=True)
            except LinkAPICtrlParsModel.DoesNotExist:
                pass
            if serializer.is_valid():
                serializer.save(linkapi_dis=linkapi_dis)
                if 'ctrl' in locals():
                    message = 'SkyCoMuS control parameters updated successfully'
                else:
                    message = 'SkyCoMuS control parameters saved successfully'
                return Response({'success': message}, status=status.HTTP_201_CREATED)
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
            linkapi_ctrl_pars = get_object_or_404(LinkAPICtrlParsModel, linkapi_dis=linkapi_dis)
            linkapi_ctrl_pars.delete()
            return Response({'success': 'SkyCoMuS control parameters deleted successfully!'},
                            status=status.HTTP_204_NO_CONTENT)
        except LinkAPIDisModel.DoesNotExist:
            return Response({'error': 'SkyCoMuS model not found'}, status=status.HTTP_404_NOT_FOUND)


class LinkAPIOutParsView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')

        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            out_pars = LinkAPIOutParsModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIOutParsSerializer(out_pars)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIOutParsModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its output parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIOutParsSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                output = LinkAPIOutParsModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIOutParsSerializer(output, data=request.data, partial=True)
            except LinkAPIOutParsModel.DoesNotExist:
                pass
            if serializer.is_valid():
                serializer.save(linkapi_dis=linkapi_dis)
                if 'output' in locals():
                    message = 'SkyCoMuS output parameters updated successfully'
                else:
                    message = 'SkyCoMuS output parameters saved successfully'
                return Response({'success': message}, status=status.HTTP_201_CREATED)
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
            out_pars = LinkAPIOutParsModel.objects.get(linkapi_dis=linkapi_dis)
            out_pars.delete()
            return Response({'success': 'SkyCoMuS output parameters deleted successfully'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIOutParsModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its output parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPISpaceView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')

        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            out_pars = LinkAPISpaceModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPISpaceSerializer(out_pars)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISpaceModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its space parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPISpaceSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                space = LinkAPISpaceModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPISpaceSerializer(space, data=request.data, partial=True)
            except LinkAPISpaceModel.DoesNotExist:
                pass

            if serializer.is_valid():
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    count = ctrl_pars.num_row + ctrl_pars.num_col
                    if not all([ctrl_pars.num_layer, ctrl_pars.num_row, ctrl_pars.num_col]):
                        return Response({'error': 'Some fields in LinkAPICtrlParsModel are missing'},
                                        status=status.HTTP_400_BAD_REQUEST)
                    if len(serializer.validated_data['data']['atti']) != count:
                        return Response({'error': f'Length of atti does not match with {count}'},
                                        status=status.HTTP_400_BAD_REQUEST)
                    num_ids = serializer.validated_data['data']['num_id']
                    if len(num_ids) != count:
                        return Response({'error': f'Length of num_id does not match with {count}'},
                                        status=status.HTTP_400_BAD_REQUEST)
                    for i, num_id in enumerate(num_ids):
                        if i < ctrl_pars.num_row:
                            if num_id != i + 1:
                                return Response({'error': 'Invalid num_id for row'},
                                                status=status.HTTP_400_BAD_REQUEST)
                        else:
                            if num_id != i - ctrl_pars.num_row + 1:
                                return Response({'error': 'Invalid num_id for column'},
                                                status=status.HTTP_400_BAD_REQUEST)
                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)

                serializer.save(linkapi_dis=linkapi_dis)
                if 'space' in locals():
                    message = 'SkyCoMuS space parameters updated successfully'
                else:
                    message = 'SkyCoMuS space parameters saved successfully'
                return Response({'success': message}, status=status.HTTP_201_CREATED)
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
            space_pars = LinkAPISpaceModel.objects.get(linkapi_dis=linkapi_dis)
            space_pars.delete()
            return Response({'success': 'SkyCoMuS space parameters deleted successfully'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPISpaceModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its space parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPILpfPropView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            lpf_prop = LinkAPILpfPropModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPILpfPropSerializer(lpf_prop)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPILpfPropModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its LPF layer property parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPILpfPropSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                lpf_prop = LinkAPILpfPropModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPILpfPropSerializer(lpf_prop, data=request.data, partial=True)
            except LinkAPILpfPropModel.DoesNotExist:
                pass

            if serializer.is_valid():
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_layer = ctrl_pars.num_layer

                    type_list = serializer.validated_data.get('data', {}).get('type', [])
                    cbd_list = serializer.validated_data.get('data', {}).get('cbd', [])
                    ibs_list = serializer.validated_data.get('data', {}).get('ibs', [])

                    if len(type_list) != num_layer or len(cbd_list) != num_layer or len(ibs_list) != num_layer:
                        return Response({'error': f'Length of type, cbd, and ibs should be {num_layer}'},
                                        status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)

                serializer.save(linkapi_dis=linkapi_dis)
                if 'lpf_prop' in locals():
                    message = 'SkyCoMuS LPF layer property parameters updated successfully'
                else:
                    message = 'SkyCoMuS LPF layer property parameters saved successfully'
                return Response({'success': message}, status=status.HTTP_201_CREATED)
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
            lpf_prop = LinkAPILpfPropModel.objects.get(linkapi_dis=linkapi_dis)
            lpf_prop.delete()
            return Response({'success': 'SkyCoMuS LPF layer property parameters deleted successfully'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPILpfPropModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its LPF layer property parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPIBcfPropView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            lpf_prop = LinkAPIBcfPropModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIBcfPropSerializer(lpf_prop)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIBcfPropModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its BCF layer property parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIBcfPropSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                bcf_prop = LinkAPIBcfPropModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIBcfPropSerializer(bcf_prop, data=request.data, partial=True)
            except LinkAPIBcfPropModel.DoesNotExist:
                pass

            if serializer.is_valid():
                try:
                    ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
                    num_layer = ctrl_pars.num_layer

                    type_list = serializer.validated_data.get('data', {}).get('type', [])
                    trpy_list = serializer.validated_data.get('data', {}).get('trpy', [])
                    ibs_list = serializer.validated_data.get('data', {}).get('ibs', [])

                    if len(type_list) != num_layer or len(trpy_list) != num_layer or len(ibs_list) != num_layer:
                        return Response({'error': f'Length of type, trpy, and ibs should be {num_layer}'},
                                        status=status.HTTP_400_BAD_REQUEST)

                except LinkAPICtrlParsModel.DoesNotExist:
                    return Response({'error': 'LinkAPICtrlParsModel not found for this SkyCoMuS model'},
                                    status=status.HTTP_404_NOT_FOUND)

                serializer.save(linkapi_dis=linkapi_dis)
                if 'bcf_prop' in locals():
                    message = 'SkyCoMuS BCF layer property parameters updated successfully'
                else:
                    message = 'SkyCoMuS BCF layer property parameters saved successfully'
                return Response({'success': message}, status=status.HTTP_201_CREATED)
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
            bcf_prop = LinkAPIBcfPropModel.objects.get(linkapi_dis=linkapi_dis)
            bcf_prop.delete()
            return Response({'success': 'SkyCoMuS BCF layer property parameters deleted successfully'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIBcfPropModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its BCF layer property parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPIGridParsView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            grid_pars = LinkAPIGridParsModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIGridParsSerializer(grid_pars)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIGridParsModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its grid parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            ctrl_pars = LinkAPICtrlParsModel.objects.get(linkapi_dis=linkapi_dis)
            if 'data' in request.data:
                for param_name in request.data['data']:
                    param_data = request.data['data'].get(param_name)
                    num_layer = ctrl_pars.num_layer
                    num_row = ctrl_pars.num_row
                    num_col = ctrl_pars.num_col
                    expected_length = num_layer * num_row * num_col
                    if param_data:
                        if not isinstance(param_data, list) or len(param_data) != expected_length:
                            return Response({'error': f"'{param_name}' should be a list with length {expected_length}"},
                                            status=status.HTTP_400_BAD_REQUEST)
                        for value in param_data:
                            if not isinstance(value, (int, float)):
                                return Response(
                                    {'error': f"All values in '{param_name}' should be integers or floats."},
                                    status=status.HTTP_400_BAD_REQUEST)
            serializer = LinkAPIGridParsSerializer(data=request.data)
            serializer.is_valid(raise_exception=True)
            try:
                grid_pars = LinkAPIGridParsModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIGridParsSerializer(grid_pars, data=request.data, partial=True)
            except LinkAPIGridParsModel.DoesNotExist:
                pass
            serializer.is_valid(raise_exception=True)
            serializer.save(linkapi_dis=linkapi_dis)
            if 'grid_pars' in locals():
                message = 'SkyCoMuS grid parameters updated successfully'
            else:
                message = 'SkyCoMuS grid parameters saved successfully'
            return Response({'success': message}, status=status.HTTP_201_CREATED)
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
            grid_pars = LinkAPIGridParsModel.objects.get(linkapi_dis=linkapi_dis)
            grid_pars.delete()
            return Response({'success': 'SkyCoMuS grid parameters deleted successfully'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIGridParsModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its grid parameters not found'},
                            status=status.HTTP_404_NOT_FOUND)


class LinkAPIPeriodView(APIView):
    def get(self, request):
        user_name = request.query_params.get('user_name')
        project_name = request.query_params.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            out_pars = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
            serializer = LinkAPIPeriodSerializer(out_pars)
            return Response(serializer.data, status=status.HTTP_200_OK)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIPeriodModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its period not found'},
                            status=status.HTTP_404_NOT_FOUND)

    def post(self, request):
        serializer = LinkAPIPeriodSerializer(data=request.data)
        user_name = request.data.get('user_name')
        project_name = request.data.get('project_name')
        if not user_name or not project_name:
            return Response({"error": "'user_name' and 'project_name' parameters are required"},
                            status=status.HTTP_400_BAD_REQUEST)
        try:
            linkapi_dis = LinkAPIDisModel.objects.get(user_name=user_name, project_name=project_name)
            try:
                ctrl = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
                serializer = LinkAPIPeriodSerializer(ctrl, data=request.data, partial=True)
            except LinkAPIPeriodModel.DoesNotExist:
                pass
            if serializer.is_valid():
                serializer.save(linkapi_dis=linkapi_dis)
                if 'ctrl' in locals():
                    message = 'SkyCoMuS period parameters updated successfully'
                else:
                    message = 'SkyCoMuS period parameters saved successfully'
                return Response({'success': message}, status=status.HTTP_201_CREATED)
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
            period = LinkAPIPeriodModel.objects.get(linkapi_dis=linkapi_dis)
            period.delete()
            return Response({'success': 'SkyCoMuS period parameters deleted successfully'},
                            status=status.HTTP_204_NO_CONTENT)
        except (LinkAPIDisModel.DoesNotExist, LinkAPIPeriodModel.DoesNotExist):
            return Response({'error': 'This SkyCoMuS model or its period not found'}, status=status.HTTP_404_NOT_FOUND)
