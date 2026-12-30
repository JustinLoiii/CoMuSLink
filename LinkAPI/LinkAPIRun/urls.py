from django.urls import path

from . import results
from .views import LinkAPIRunView

urlpatterns = [
    path('run/', LinkAPIRunView.as_view(), name='run'),
    path('results/<uuid:run_id>/', results.run_result, name='run-result'),
    path('results/<uuid:run_id>/lake-stage/', results.lake_stage, name='lake-stage'),
    path('results/<uuid:run_id>/files/<str:filename>/', results.run_output, name='run-output'),
]
