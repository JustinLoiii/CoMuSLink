# Security and model privacy

Report suspected security issues privately to [the maintainers](mailto:zhenjiangwu@stu.xjtu.edu.cn). Include the affected component, version, expected behaviour and a minimal example using synthetic data. Remove credentials, project paths and confidential inputs before sharing.

- **LinkAgent** reads a personal API key from a local file. Use [the empty template](LinkAgent/Key.example.json). Rotate any exposed key with the provider. Review project context before sharing it with an external language model.
- **LinkAPI** starts a development server on `127.0.0.1`. Keep it local. A run identifier locates an output and does not authenticate a user. For shared deployments, configure authentication, access controls, TLS, secret management and output retention.
- **LinkGIS** uses a licensed desktop runtime. Review proposed edits before approval. Use a separate workspace for experiments and protect the original project.
- **All workflows** can produce large outputs containing project details. Keep databases, logs, result files and native binaries out of issue attachments.
