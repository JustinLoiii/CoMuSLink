"""Django settings for LinkAPI."""

import os
import secrets
from pathlib import Path


BASE_DIR = Path(__file__).resolve().parent.parent
STATE_DIR = Path(os.environ.get("LINKAPI_STATE_DIR", BASE_DIR / ".linkapi-local")).resolve()
STATE_DIR.mkdir(parents=True, exist_ok=True)
RUN_ROOT = STATE_DIR / "runs"

DEBUG = os.environ.get("LINKAPI_DEBUG", "0") == "1"
SECRET_KEY = os.environ.get("LINKAPI_SECRET_KEY") or secrets.token_urlsafe(48)
ALLOWED_HOSTS = os.environ.get("LINKAPI_ALLOWED_HOSTS", "127.0.0.1,localhost").split(",")

INSTALLED_APPS = [
    "django.contrib.admin",
    "django.contrib.auth",
    "django.contrib.contenttypes",
    "django.contrib.sessions",
    "django.contrib.messages",
    "django.contrib.staticfiles",
    "rest_framework",
    "LinkAPIDis",
    "LinkAPIBnd",
    "LinkAPIRun",
]
MIDDLEWARE = [
    "django.middleware.security.SecurityMiddleware",
    "django.contrib.sessions.middleware.SessionMiddleware",
    "django.middleware.common.CommonMiddleware",
    "django.middleware.csrf.CsrfViewMiddleware",
    "django.contrib.auth.middleware.AuthenticationMiddleware",
    "django.contrib.messages.middleware.MessageMiddleware",
    "django.middleware.clickjacking.XFrameOptionsMiddleware",
]
ROOT_URLCONF = "linkapi.urls"
WSGI_APPLICATION = "linkapi.wsgi.application"
ASGI_APPLICATION = "linkapi.asgi.application"
TEMPLATES = [{
    "BACKEND": "django.template.backends.django.DjangoTemplates",
    "APP_DIRS": True,
    "OPTIONS": {"context_processors": [
        "django.template.context_processors.request",
        "django.contrib.auth.context_processors.auth",
        "django.contrib.messages.context_processors.messages",
    ]},
}]

DATABASES = {"default": {"ENGINE": "django.db.backends.sqlite3", "NAME": STATE_DIR / "linkapi.sqlite3"}}
if os.environ.get("LINKAPI_MYSQL_DATABASE"):
    import pymysql

    pymysql.install_as_MySQLdb()
    DATABASES["default"] = {
        "ENGINE": "django.db.backends.mysql",
        "NAME": os.environ["LINKAPI_MYSQL_DATABASE"],
        "USER": os.environ["LINKAPI_MYSQL_USER"],
        "PASSWORD": os.environ["LINKAPI_MYSQL_PASSWORD"],
        "HOST": os.environ.get("LINKAPI_MYSQL_HOST", "localhost"),
        "PORT": os.environ.get("LINKAPI_MYSQL_PORT", "3306"),
        "OPTIONS": {"charset": "utf8mb4"},
    }

DATA_UPLOAD_MAX_MEMORY_SIZE = 64 * 1024 * 1024
LANGUAGE_CODE = "en-us"
TIME_ZONE = "Asia/Shanghai"
USE_TZ = True
STATIC_URL = "/static/"
DEFAULT_AUTO_FIELD = "django.db.models.AutoField"
