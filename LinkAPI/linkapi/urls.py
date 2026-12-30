"""Routes for the model API and the Hampen example."""

from django.conf import settings
from django.contrib import admin
from django.http import FileResponse
from django.urls import include, path
from django.views.decorators.http import require_safe
from django.views.generic import RedirectView


@require_safe
def hampen_viewer(request):
    page = settings.BASE_DIR / "Example" / "hampen" / "results.html"
    return FileResponse(page.open("rb"), content_type="text/html; charset=utf-8")


urlpatterns = [
    path("", RedirectView.as_view(pattern_name="hampen-viewer"), name="index"),
    path("admin/", admin.site.urls),
    path("api/", include("LinkAPIDis.urls")),
    path("api/", include("LinkAPIBnd.urls")),
    path("api/", include("LinkAPIRun.urls")),
    path("examples/hampen/", hampen_viewer, name="hampen-viewer"),
]
