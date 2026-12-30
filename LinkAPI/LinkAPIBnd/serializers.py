from rest_framework import serializers

from .models import LinkAPISHBModel, LinkAPIGHBModel, LinkAPIRCHModel, LinkAPIWELModel, LinkAPIDRNModel, LinkAPIEVTModel, \
    LinkAPIHFBModel, LinkAPIRIVModel, LinkAPIIBSModel, LinkAPISTRCtrlModel, LinkAPISTRPeriodModel, LinkAPISTRGridModel, \
    LinkAPISTRWaterUseModel, LinkAPISTRDrnModel, LinkAPIRESCtrlModel, LinkAPIRESPeriodModel, LinkAPIRESGridModel, \
    LinkAPILAKCtrlModel, LinkAPILAKPeriodModel, LinkAPILAKGridModel, LinkAPIREGModel, LinkAPISUBCtrlModel, LinkAPISUBMzModel, \
    LinkAPISUBNdbLyrModel, LinkAPISUBNdbGridModel, LinkAPISUBDbLyrModel, LinkAPISUBDbGridModel


class LinkAPISHBSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPISHBModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPIGHBSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPIGHBModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPIRCHSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPIRCHModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPIWELSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPIWELModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPIDRNSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPIDRNModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPIEVTSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPIEVTModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        if "evt" not in data:
            raise serializers.ValidationError("The input parameter must include the 'evt' parameter.")
        if "num_seg" not in data:
            raise serializers.ValidationError("The input parameter must include the 'num_seg' parameter.")
        evt = int(data["evt"])
        num_seg = int(data["num_seg"])
        if evt not in (1, 2):
            raise serializers.ValidationError("'evt' should be 1 or 2.")
        if num_seg < 2 or num_seg > 20:
            raise serializers.ValidationError(
                "'num_seg' should be less than or equal to 20 and greater than or equal to 2.")
        return data


class LinkAPIHFBSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPIHFBModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPIRIVSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPIRIVModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPIIBSSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPIIBSModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError(f"The 'data' field is required.")
        return data


class LinkAPISTRCtrlSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPISTRCtrlModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        if not isinstance(data, dict):
            raise serializers.ValidationError("The 'data' field must be a dictionary.")
        keys = sorted(data["data"].keys(), key=lambda x: int(x))
        expected_keys = [str(i) for i in range(1, len(keys) + 1)]
        if keys != expected_keys:
            raise serializers.ValidationError("The keys in the 'data' dictionary must start from 1 and be consecutive.")
        for key, value in data["data"].items():
            if not isinstance(int(key), int):
                raise serializers.ValidationError("Each key in the 'data' dictionary must be an integer.")
            if not isinstance(value, list) or len(value) != 9:
                raise serializers.ValidationError(
                    "Each value in the 'data' dictionary must be a list of exactly 9 integers.")
            if not all(isinstance(item, int) for item in value):
                raise serializers.ValidationError("Each item in the lists of the 'data' dictionary must be an integer.")
        return data


class LinkAPISTRPeriodSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPISTRPeriodModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPISTRGridSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPISTRGridModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPISTRWaterUseSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPISTRWaterUseModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']
    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPISTRDrnSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPISTRDrnModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']
    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPIRESCtrlSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPIRESCtrlModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        if not isinstance(data, dict):
            raise serializers.ValidationError("The 'data' field must be a dictionary.")
        for key, value in data["data"].items():
            if not isinstance(int(key), int):
                raise serializers.ValidationError("Each key in the 'data' dictionary must be an integer.")
            if not isinstance(value, list) or len(value) != 4:
                raise serializers.ValidationError(
                    "Each value in the 'data' dictionary must be a list of exactly 4 integers.")
            if not all(isinstance(item, (int, float)) for item in value):
                raise serializers.ValidationError(
                    "Each item in the lists of the 'data' dictionary must be an integer/float.")
        return data


class LinkAPIRESPeriodSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPIRESPeriodModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPIRESGridSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPIRESGridModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPILAKCtrlSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPILAKCtrlModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        if not isinstance(data, dict):
            raise serializers.ValidationError("The 'data' field must be a dictionary.")
        for key, value in data["data"].items():
            if not isinstance(int(key), int):
                raise serializers.ValidationError("Each key in the 'data' dictionary must be an integer.")
            if not isinstance(value, list) or len(value) != 13:
                raise serializers.ValidationError(
                    "Each value in the 'data' dictionary must be a list of exactly 13 integers/floats.")
            if not all(isinstance(item, (int, float)) for item in value):
                raise serializers.ValidationError(
                    "Each item in the lists of the 'data' dictionary must be an integer/float.")
        return data


class LinkAPILAKPeriodSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPILAKPeriodModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPILAKGridSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPILAKGridModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPIREGSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPIREGModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPISUBCtrlSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPISUBCtrlModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "num_ndb" not in data:
            raise serializers.ValidationError("The input parameter must include the 'num_ndb' parameter.")
        if "num_db" not in data:
            raise serializers.ValidationError("The input parameter must include the 'num_db' parameter.")
        if "num_mz" not in data:
            raise serializers.ValidationError("The input parameter must include the 'num_mz' parameter.")
        if "nn" not in data:
            raise serializers.ValidationError("The input parameter must include the 'nn' parameter.")
        if "acc" not in data:
            raise serializers.ValidationError("The input parameter must include the 'acc' parameter.")
        if "it_min" not in data:
            raise serializers.ValidationError("The input parameter must include the 'it_min' parameter.")
        if "dsh_opt" not in data:
            raise serializers.ValidationError("The input parameter must include the 'dsh_opt' parameter.")

        num_ndb = data.get('num_ndb')
        num_db = data.get('num_db')
        num_mz = data.get('num_mz')
        nn = data.get('nn')
        acc = data.get('acc')
        dsh_opt = data.get('dsh_opt')

        if num_ndb < 0 or num_db < 0:
            raise serializers.ValidationError(
                "The parameters 'num_ndb' and 'num_db' must be greater than or equal to 0. Please check!")
        if num_ndb + num_db == 0:
            raise serializers.ValidationError(
                "The parameters 'num_ndb' and 'num_db' must have at least one value not equal to 0. Please check!")
        if num_db > 0:
            if num_mz <= 0:
                raise serializers.ValidationError(
                    "When simulating delayed confining units, the 'num_mz' parameter cannot be set to 0. Please check!")
            if nn <= 5 or nn >= 100:
                raise serializers.ValidationError("The valid range for the 'nn' parameter is 5 to 100. Please check!")
            if acc < 0 or acc > 0.6:
                raise serializers.ValidationError(
                    "The valid range for the 'acc' parameter is 0.0 to 0.6. Please check!")
            if dsh_opt not in (1, 2):
                raise serializers.ValidationError("The 'dsh_opt' parameter must be either 1 or 2. Please check!")
        return data


class LinkAPISUBMzSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPISUBMzModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPISUBNdbLyrSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPISUBNdbLyrModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPISUBNdbGridSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPISUBNdbGridModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPISUBDbLyrSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPISUBDbLyrModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data


class LinkAPISUBDbGridSerializer(serializers.ModelSerializer):
    class Meta:
        model = LinkAPISUBDbGridModel
        exclude = ['linkapi_dis']
        read_only_fields = ['linkapi_dis']

    def validate(self, data):
        if "data" not in data:
            raise serializers.ValidationError("The input parameter must include the 'data' parameter.")
        return data
