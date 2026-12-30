# LinkAgent

**CoMuSLink · Agent-assisted groundwater modelling**

LinkAgent uses the active LinkGIS project to answer modelling questions and propose edits. The language model interprets the request. The host checks the proposed tool, arguments and project state, then asks for confirmation before a write or simulation.

![LinkGIS and LinkAgent share the model project, including the map document, geodatabase and project database.](assets/LinkAgent.png)

## Try it in LinkGIS

The LinkGIS installer includes the desktop client. Use a licensed installation of ArcGIS Desktop 10.4 on Windows with .NET Framework 4.5.2.

1. Copy [Key.example.json](Key.example.json) to `%LOCALAPPDATA%\CoMuSLink\LinkAgent\Key.json`. Create the parent directories if necessary. Set `deepseek` to your personal API key. A key file beside the installed extension takes precedence.
2. Open the LinkGIS toolbar in ArcMap and select **LinkAgent**. Use a disposable project for the first editing session.
3. Review the selected tool and its arguments before confirming an operation. Verify the updated values in the project.

| Example request | What to check |
| --- | --- |
| “Create a LinkGIS project.” | Supply the missing workspace and project name when asked. |
| “How many layers, rows and columns does the current model have?” | Compare the reply with the grid in the active project. |
| “Set the maximum number of iterations to 250.” | Inspect the proposed value before confirming. Read it back after execution. |

Requests, selected conversation history and project context can be sent to DeepSeek over HTTPS. Use data you are authorised to share. Keep local credentials, conversation logs and model files private.

## Test the planning library offline

In a Visual Studio 2015 Developer Command Prompt with the .NET Framework 4.5.2 targeting pack, run the following from the LinkAgent directory.

```bat
msbuild LinkAgent.csproj /t:Test /p:Configuration=Release
```

This produces `bin\Release\LinkAgent.dll` and runs [eight checks](Tests/Offline.cs) without ArcMap, a key or network access. The tests check tool eligibility, missing credentials, parameter values, bilingual requests, clarification and confirmation.

## Inside the integration

| Component | Responsibility |
| --- | --- |
| [DeepSeekGateway](Application/DeepSeekGateway.cs) | Normalise modelling instructions and stream answers. |
| [DeepSeekStructuredPlanner](Application/DeepSeekStructuredPlanner.cs) | Check a proposed tool and its arguments against the request and registered capabilities. |
| [StructuredToolPlanFactory](Application/StructuredToolPlanFactory.cs) | Validate types, collect missing fields and determine whether approval is required. |
| [Tool registry](Tools/ToolRegistry.cs) | Define tool interfaces and execution context. |
| [Orchestrator](Application/LinkAgentOrchestrator.cs) and [loopback service](Host/LinkAgentLoopbackServer.cs) | Connect the conversation to project state, tools, approvals and execution events. |

The standalone project builds the planning library. The desktop adapters, [model context reader](Tools/ModelContextTool.cs) and [WPF view](View/) compile inside LinkGIS with ArcObjects, CefSharp and the desktop tools.

### Chat client and MCP

Build the bilingual [React and assistant-ui client](AgentWeb/) with Node.js 22.12 or later.

```sh
cd AgentWeb
npm ci
npm run build
```

The client connects to the desktop loopback service. The optional [MCP adapter](Mcp/README.md) exposes nine operations for managing a session, sending requests and retrieving events. See the [tool catalogue](Mcp/linkagent.mcp.json) and [client skill](Mcp/linkagent/SKILL.md).

## Citation and licence

**Zhenjiang Wu and Wen Lu** · [Software citation](CITATION.cff)  
*CoMuSLink: Decoupling groundwater modelling workflows from numerical simulation*

[MIT](LICENSE) covers original source code, examples and documentation. Use of LinkGIS and access to DeepSeek are governed separately.
