from django.urls import path

from .views import LinkAPISHBView, LinkAPIGHBView, LinkAPIRCHView, LinkAPIWELView, LinkAPIDRNView, LinkAPIEVTView, LinkAPIHFBView, \
    LinkAPIRIVView, LinkAPIIBSView, LinkAPISTRCtrlView, LinkAPISTRPeriodView, LinkAPISTRGridView, LinkAPISTRWaterUseView, \
    LinkAPISTRDrnView, LinkAPIRESCtrlView, LinkAPIRESPeriodView, LinkAPIRESGridView, LinkAPILAKCtrlView, LinkAPILAKPeriodView, \
    LinkAPILAKGridView, LinkAPIREGView, LinkAPISUBCtrlView, LinkAPISUBMzView, LinkAPISUBNdbLyrView, LinkAPISUBNdbGridView, \
    LinkAPISUBDbLyrView, LinkAPISUBDbGridView

urlpatterns = [
    path('linkAPISHB/', LinkAPISHBView.as_view(), name='linkapi_shb'),
    path('linkAPIGHB/', LinkAPIGHBView.as_view(), name='linkapi_ghb'),
    path('linkAPIRCH/', LinkAPIRCHView.as_view(), name='linkapi_rch'),
    path('linkAPIWEL/', LinkAPIWELView.as_view(), name='linkapi_wel'),
    path('linkAPIDRN/', LinkAPIDRNView.as_view(), name='linkapi_drn'),
    path('linkAPIEVT/', LinkAPIEVTView.as_view(), name='linkapi_evt'),
    path('linkAPIHFB/', LinkAPIHFBView.as_view(), name='linkapi_hfb'),
    path('linkAPIRIV/', LinkAPIRIVView.as_view(), name='linkapi_riv'),
    path('linkAPIIBS/', LinkAPIIBSView.as_view(), name='linkapi_ibs'),
    path('linkAPISTR/ctrlpars/', LinkAPISTRCtrlView.as_view(), name='linkapi_str_ctrl'),
    path('linkAPISTR/period/', LinkAPISTRPeriodView.as_view(), name='linkapi_str_period'),
    path('linkAPISTR/grid/', LinkAPISTRGridView.as_view(), name='linkapi_str_grid'),
    path('linkAPISTR/wateruse/', LinkAPISTRWaterUseView.as_view(), name='linkapi_str_water_use'),
    path('linkAPISTR/drn/', LinkAPISTRDrnView.as_view(), name='linkapi_str_drn'),
    path('linkAPIRES/ctrlpars/', LinkAPIRESCtrlView.as_view(), name='linkapi_res_ctrl'),
    path('linkAPIRES/period/', LinkAPIRESPeriodView.as_view(), name='linkapi_res_period'),
    path('linkAPIRES/grid/', LinkAPIRESGridView.as_view(), name='linkapi_res_grid'),
    path('linkAPILAK/ctrlpars/', LinkAPILAKCtrlView.as_view(), name='linkapi_lak_ctrl'),
    path('linkAPILAK/period/', LinkAPILAKPeriodView.as_view(), name='linkapi_lak_period'),
    path('linkAPILAK/grid/', LinkAPILAKGridView.as_view(), name='linkapi_lak_grid'),
    path('linkAPIREG/', LinkAPIREGView.as_view(), name='linkapi_reg'),
    path('linkAPISUB/ctrlpars/', LinkAPISUBCtrlView.as_view(), name='linkapi_sub_ctrl'),
    path('linkAPISUB/mz/', LinkAPISUBMzView.as_view(), name='linkapi_sub_mz'),
    path('linkAPISUB/ndb/lyr/', LinkAPISUBNdbLyrView.as_view(), name='linkapi_sub_ndb_lyr'),
    path('linkAPISUB/ndb/grid/', LinkAPISUBNdbGridView.as_view(), name='linkapi_sub_ndb_grid'),
    path('linkAPISUB/db/lyr/', LinkAPISUBDbLyrView.as_view(), name='linkapi_sub_db_lyr'),
    path('linkAPISUB/db/grid/', LinkAPISUBDbGridView.as_view(), name='linkapi_sub_db_grid'),
]
