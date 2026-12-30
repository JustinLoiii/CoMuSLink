"""MCP stdio adapter for an already running LinkAgent loopback server.

This process is optional and never runs inside ArcMap. It uses only Python's
standard library. Set LINKAGENT_URL to the Agent window's loopback URL.
"""
import json
import os
import sys
import urllib.error
import urllib.parse
import urllib.request


PROTOCOL_VERSION = "2025-03-26"
TOOLS = [
    ("session", "Read Agent connection and model status.", {}),
    ("list_capabilities", "List the registered LinkAgent tools and permissions.", {}),
    ("create_thread", "Create a conversation thread.", {}),
    ("send_message", "Send natural language to a thread; writes require a separate approval.",
     {"thread_id": "string", "content": "string"}),
    ("get_thread", "Read a thread and its recorded events.", {"thread_id": "string"}),
    ("get_events", "Replay thread events after a cursor.", {"thread_id": "string", "cursor": "integer"}),
    ("approve_plan", "Explicitly approve and execute a pending plan.", {"plan_id": "string"}),
    ("cancel_run", "Request cancellation of a running plan.", {"plan_id": "string"}),
    ("get_artifact", "Read an Agent artifact reference.", {"artifact_id": "string"}),
]


def _schema(fields):
    return {"type": "object", "properties": {key: {"type": typ} for key, typ in fields.items()},
            "required": [key for key in fields if key != "cursor"], "additionalProperties": False}


def _base_url():
    value = os.environ.get("LINKAGENT_URL", "").strip().rstrip("/")
    parsed = urllib.parse.urlparse(value)
    if (parsed.scheme != "http" or parsed.hostname != "127.0.0.1" or not parsed.port or
            parsed.path not in ("", "/") or parsed.params or parsed.query or parsed.fragment or
            parsed.username is not None or parsed.password is not None):
        raise ValueError("Set LINKAGENT_URL to http://127.0.0.1:<Agent port>/")
    return value


def _request(method, path, data=None):
    url = _base_url() + path
    payload = None if data is None else json.dumps(data, ensure_ascii=False).encode("utf-8")
    request = urllib.request.Request(url, data=payload, method=method,
                                     headers={"Content-Type": "application/json; charset=utf-8", "Accept-Language": "zh-CN"})
    try:
        with urllib.request.urlopen(request, timeout=120) as response:
            body = response.read(40 * 1024 * 1024 + 1)
            if len(body) > 40 * 1024 * 1024:
                raise RuntimeError("Agent response exceeds the MCP adapter's 40 MB limit")
            if response.headers.get_content_type() == "text/event-stream":
                return [json.loads(line[6:]) for line in body.decode("utf-8").splitlines() if line.startswith("data: ")]
            return json.loads(body.decode("utf-8"))
    except urllib.error.HTTPError as error:
        raise RuntimeError("Agent HTTP %s: %s" % (error.code, error.read(4096).decode("utf-8", "replace")))


def _segment(value, name):
    if not isinstance(value, str) or not value or len(value) > 128 or not all(c.isalnum() or c in "_-" for c in value):
        raise ValueError("Invalid %s" % name)
    return value


def _call(name, args):
    if name == "session":
        return _request("GET", "/api/agent/session")
    if name == "list_capabilities":
        return _request("GET", "/api/agent/tools")
    if name == "create_thread":
        return _request("POST", "/api/agent/threads", {})
    if name == "send_message":
        thread = _segment(args.get("thread_id"), "thread_id")
        content = args.get("content")
        if not isinstance(content, str) or not content.strip() or len(content) > 200000:
            raise ValueError("content must be nonempty text under 200000 characters")
        return _request("POST", "/api/agent/threads/%s/messages" % thread, {"content": content})
    if name == "get_thread":
        return _request("GET", "/api/agent/threads/%s" % _segment(args.get("thread_id"), "thread_id"))
    if name == "get_events":
        thread = _segment(args.get("thread_id"), "thread_id")
        cursor = args.get("cursor", 0)
        if not isinstance(cursor, int) or isinstance(cursor, bool) or cursor < 0:
            raise ValueError("cursor must be a nonnegative integer")
        return _request("GET", "/api/agent/threads/%s/events?cursor=%d" % (thread, cursor))
    if name == "approve_plan":
        return _request("POST", "/api/agent/plans/%s/approve" % _segment(args.get("plan_id"), "plan_id"), {})
    if name == "cancel_run":
        return _request("POST", "/api/agent/runs/%s/cancel" % _segment(args.get("plan_id"), "plan_id"), {})
    if name == "get_artifact":
        return _request("GET", "/api/agent/artifacts/%s" % _segment(args.get("artifact_id"), "artifact_id"))
    raise ValueError("Unknown tool: %s" % name)


def _handle(message):
    method = message.get("method")
    if method == "initialize":
        return {"protocolVersion": PROTOCOL_VERSION, "capabilities": {"tools": {}},
                "serverInfo": {"name": "linkagent", "version": "1.0.0"}}
    if method == "notifications/initialized" or method == "ping":
        return {} if method == "ping" else None
    if method == "tools/list":
        return {"tools": [{"name": name, "description": description, "inputSchema": _schema(fields)}
                          for name, description, fields in TOOLS]}
    if method == "tools/call":
        params = message.get("params")
        try:
            if not isinstance(params, dict):
                raise ValueError("Tool parameters must be an object")
            arguments = params.get("arguments", {})
            if not isinstance(arguments, dict):
                raise ValueError("Tool arguments must be an object")
            result = _call(params.get("name"), arguments)
            return {"content": [{"type": "text", "text": json.dumps(result, ensure_ascii=False)}]}
        except (ValueError, RuntimeError, urllib.error.URLError, TimeoutError) as error:
            return {"isError": True, "content": [{"type": "text", "text": str(error)}]}
    raise ValueError("Unsupported method: %s" % method)


def main():
    if hasattr(sys.stdin, "reconfigure"):
        sys.stdin.reconfigure(encoding="utf-8")
        sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    for line in sys.stdin:
        try:
            message = json.loads(line)
        except json.JSONDecodeError as error:
            sys.stdout.write(json.dumps({"jsonrpc": "2.0", "id": None,
                                         "error": {"code": -32700, "message": str(error)}}) + "\n")
            sys.stdout.flush()
            continue
        if not isinstance(message, dict):
            sys.stdout.write(json.dumps({"jsonrpc": "2.0", "id": None,
                                         "error": {"code": -32600, "message": "MCP message must be an object"}}) + "\n")
            sys.stdout.flush()
            continue
        try:
            result = _handle(message)
            if "id" in message and result is not None:
                sys.stdout.write(json.dumps({"jsonrpc": "2.0", "id": message["id"], "result": result}, ensure_ascii=False) + "\n")
                sys.stdout.flush()
        except Exception as error:
            if isinstance(message, dict) and "id" in message:
                sys.stdout.write(json.dumps({"jsonrpc": "2.0", "id": message["id"],
                                             "error": {"code": -32603, "message": str(error)}}) + "\n")
                sys.stdout.flush()


if __name__ == "__main__":
    main()
