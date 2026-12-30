from django.urls import path

from .views import LinkAPIModelView, LinkAPICtrlParsView, LinkAPIOutParsView, LinkAPISpaceView, LinkAPILpfPropView, \
    LinkAPIBcfPropView, LinkAPIGridParsView, LinkAPIPeriodView

urlpatterns = [
    path('createModel/', LinkAPIModelView.as_view(), name='create_directory'),
    path('linkAPICtrlPars/', LinkAPICtrlParsView.as_view(), name='linkapi_ctrl_pars'),
    path('linkAPIOutPars/', LinkAPIOutParsView.as_view(), name='linkapi_output_pars'),
    path('linkAPISpace/', LinkAPISpaceView.as_view(), name='linkapi_space_pars'),
    path('linkAPILpfProperty/', LinkAPILpfPropView.as_view(), name='linkapi_lpf_property'),
    path('linkAPIBcfProperty/',LinkAPIBcfPropView.as_view(), name='linkapi_bcf_property'),
    path('linkAPIGridPars/', LinkAPIGridParsView.as_view(), name='linkapi_grid_pars'),
    path('linkAPIPeriod/', LinkAPIPeriodView.as_view(), name='linkapi_period'),
]
