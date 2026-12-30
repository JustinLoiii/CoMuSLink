from django.db import models


class LinkAPISHBModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_shb'


class LinkAPIGHBModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)
    class Meta:
        db_table = 'linkapi_ghb'


class LinkAPIRCHModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)
    rech = models.IntegerField(default=1)

    class Meta:
        db_table = 'linkapi_rch'


class LinkAPIWELModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_wel'


class LinkAPIDRNModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_drn'


class LinkAPIEVTModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)
    evt = models.IntegerField(default=1)
    num_seg = models.IntegerField(default=10)

    class Meta:
        db_table = 'linkapi_evt'


class LinkAPIHFBModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_hfb'


class LinkAPIRIVModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_riv'


class LinkAPIIBSModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_ibs'


class LinkAPISTRCtrlModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_str_ctrl'


class LinkAPISTRPeriodModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_str_period'


class LinkAPISTRGridModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_str_grid'


class LinkAPISTRWaterUseModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_str_water_use'


class LinkAPISTRDrnModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_str_drn'


class LinkAPIRESCtrlModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_res_ctrl'


class LinkAPIRESPeriodModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_res_period'


class LinkAPIRESGridModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_res_grid'


class LinkAPILAKCtrlModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_lak_ctrl'


class LinkAPILAKPeriodModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_lak_period'


class LinkAPILAKGridModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_lak_grid'


class LinkAPIREGModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_reg'


class LinkAPISUBCtrlModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    num_ndb = models.IntegerField()
    num_db = models.IntegerField()
    num_mz = models.IntegerField()
    nn = models.IntegerField()
    acc = models.FloatField()
    it_min = models.IntegerField()
    dsh_opt = models.IntegerField()

    class Meta:
        db_table = 'linkapi_sub_ctrl'


class LinkAPISUBMzModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_sub_mz'


class LinkAPISUBNdbLyrModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_sub_ndb_lyr'


class LinkAPISUBNdbGridModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_sub_ndb_grid'


class LinkAPISUBDbLyrModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_sub_db_lyr'


class LinkAPISUBDbGridModel(models.Model):
    linkapi_dis = models.OneToOneField('LinkAPIDis.LinkAPIDisModel', on_delete=models.CASCADE, primary_key=True)
    data = models.JSONField(null=True, blank=True)

    class Meta:
        db_table = 'linkapi_sub_db_grid'
