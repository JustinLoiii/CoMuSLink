# LinkAgent MCP adapter

The [stdio adapter](linkagent_mcp.py) connects an MCP client to a running LinkAgent desktop session. It uses the Python standard library. The desktop host manages project state, registered tools, approvals and model runs.

## Connect

Open LinkAgent from LinkGIS. Configure the MCP client to start `python` with the absolute path to `linkagent_mcp.py` as its argument. Pass the running service address as `LINKAGENT_URL` in the child process environment. The address must have the form `http://127.0.0.1:PORT/` with the current numeric port.

To check the adapter without a desktop session, run this command in PowerShell from the LinkAgent directory.

```powershell
'{"jsonrpc":"2.0","id":1,"method":"tools/list","params":{}}' | python Mcp/linkagent_mcp.py
```

The response lists nine MCP operations. Once connected, call `session` and `list_capabilities` to discover the host tools available to the current session.

| Task | MCP operations |
| --- | --- |
| Inspect the active session and its tools | `session`, `list_capabilities` |
| Start a conversation and send a request | `create_thread`, `send_message` |
| Inspect progress or retrieve the answer | `get_thread`, `get_events` |
| Confirm an approved change or stop a run | `approve_plan`, `cancel_run` |
| Retrieve a result reference | `get_artifact` |

Keep the returned thread and plan identifiers. Supply missing fields when prompted. Obtain explicit approval before submitting a plan for execution. Verify edits through readback and simulation completion through current output records. A dialog-opening event only records the dispatch of a command.

The [catalogue](linkagent.mcp.json) lists 196 host entries, including 64 read-only entries, 128 write entries and four run entries. The planner exposes a filtered subset based on the active registry and verified argument schemas. Consult the [client skill](linkagent/SKILL.md) for execution rules.

## 中文说明

`linkagent.mcp.json` 是 LinkGIS 内置 loopback 服务的能力清单。`linkagent_mcp.py` 是可运行的 MCP stdio 适配器，`linkagent/SKILL.md` 是客户端使用说明。适配器是可选外部进程，不参与 VS2015 构建，也不在 ArcMap 内运行。

启动前设置 `LINKAGENT_URL=http://127.0.0.1:<Agent 窗口端口>/`，然后以 MCP stdio server 方式启动 `python linkagent_mcp.py`。必须已有 LinkAgent 服务在运行；适配器不会启动 ArcMap。`session` 和 `list_capabilities` 用于确认连接及发现实际工具。

执行规则：

1. 先创建线程并发送自然语言请求。
2. `MODEL_RUN`、`MODEL_CONFIG` 和任何写入步骤必须等待用户审批计划。
3. 只允许通过白名单工具访问工程、文件和 SkyCoMuS；Agent 不得生成脚本并自行执行。`EXECUTE_PROJECT_PYTHON` 仅执行用户明确提供的原样代码，仍需审批。
4. 外部 HTTP 数据必须显式传递 `allow_network=true`，所有输入和输出均通过 SHA-256 工件记录追溯。
5. 通过 `events?cursor=n` 回放工具事件，使用 `artifact.available` 取得结果文件索引。

VS2015/ArcMap 运行时不依赖 Node、Python 或独立 MCP 服务。MCP 适配器仅供外部 MCP 客户端使用，写入与运行仍需 Agent 计划审批。清单中的其余 `UI_COMMAND_*` 仅派发旧命令并返回 `UI_COMMAND_DISPATCHED`，不代表页面数据已保存。模型运行、数据编译、删除工程和 Python 控制台的旧 UI 命令以及通用按钮点击入口已从运行时注册和 MCP 清单移除；必须使用各自专用工具与审批链。

ArcGIS Python 包管理严格核对 Desktop 10.4 注册目录和 Python 的 `Desktop10.4.pth` 绑定。安装与卸载计划展示实际解释器绝对路径，审批后执行前再次比对；另需明确的 `confirm_environment_change=true`。只允许简单包名，安装可指定精确 `name==version`。包列表为只读。脚本标准输出和错误输出分别限制为 4 MiB，并报告截断状态。

Python 脚本未传 `project_path` 时，计划固定当前 MXD；审批后执行前核对同一活动工程，切换则返回 `PROJECT_SWITCHED`。显式 `project_path` 独立于活动 MXD，但仍要求完整 LinkGIS 工程。每次 Python 操作在独立 Windows Job 中运行，超时或取消会终止其后代进程；若 Windows 无法确认终止，结果中的 `Warnings` 会明确提示后代可能仍在运行。
