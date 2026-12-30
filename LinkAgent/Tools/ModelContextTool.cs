using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using LinkAgent.Contracts;
using LinkGIS.Commom;

namespace LinkAgent.Tools
{
    /// <summary>Reads the persisted model workflow state as one bounded evidence package for the LLM.</summary>
    public sealed class ReadModelContextTool : ILinkAgentTool
    {
        public string Name { get { return "READ_MODEL_CONTEXT"; } }
        public string Permission { get { return "READ_ONLY"; } }
        public bool RequiresArcMapThread { get { return true; } }

        public ToolResult Execute(Dictionary<string, object> args, ToolExecutionContext context)
        {
            var baseResult = new ProjectContextTool().Execute(args, context);
            if (baseResult == null || !baseResult.Ok || baseResult.Data == null) return baseResult;
            try
            {
                var data = new Dictionary<string, object>(baseResult.Data, StringComparer.OrdinalIgnoreCase);
                var database = Variables.DbPath;
                data["control_parameters"] = ReadRow(database, "ControlParameter");
                data["boundary_options"] = ReadRows(database, "SELECT Boundary,Enable FROM BoundaryOptions ORDER BY Boundary");
                data["stress_periods"] = ReadRows(database, "SELECT IPER,PERLEN,NSTEP,MULTR FROM StressPeriod ORDER BY IPER");
                data["boundary_state"] = ReadRows(database, "SELECT * FROM BoundaryState ORDER BY IPER");
                data["workflow"] = new Dictionary<string, object>
                {
                    { "compiled", Status(data, "DATACOMPILE") },
                    { "run_recorded", Status(data, "MODELRUN") },
                    { "output_currentness", Value(data, "output_currentness") },
                    { "input_file_count", Count(data, "input_files") },
                    { "output_file_count", Count(data, "output_files") }
                };
                return new ToolResult { Ok = true, Code = "MODEL_CONTEXT_READ", Message = "The complete persisted model workflow context was read for the assistant.", Data = data, TraceId = context == null ? null : context.TraceId };
            }
            catch (Exception error)
            {
                return new ToolResult { Ok = false, Code = "MODEL_CONTEXT_FAILED", Message = error.Message, TraceId = context == null ? null : context.TraceId };
            }
        }

        private static Dictionary<string, object> ReadRow(string database, string table)
        {
            var rows = ReadRows(database, "SELECT * FROM [" + table + "] LIMIT 1");
            return rows.Count == 0 ? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) : rows[0];
        }

        private static List<Dictionary<string, object>> ReadRows(string database, string sql)
        {
            var rows = new List<Dictionary<string, object>>();
            using (var connection = new SQLiteConnection("Data Source=" + database + ";Version=3;Read Only=True;FailIfMissing=True;"))
            using (var command = new SQLiteCommand(sql, connection))
            {
                connection.Open();
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        var row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                        for (var i = 0; i < reader.FieldCount; i++) row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                        rows.Add(row);
                        if (rows.Count >= 512) break;
                    }
                }
            }
            return rows;
        }

        private static object Value(Dictionary<string, object> data, string key)
        { object value; return data.TryGetValue(key, out value) ? value : null; }

        private static bool Status(Dictionary<string, object> data, string key)
        {
            var statuses = Value(data, "parameter_status") as Dictionary<string, bool>;
            bool value; return statuses != null && statuses.TryGetValue(key, out value) && value;
        }

        private static int Count(Dictionary<string, object> data, string key)
        {
            var value = Value(data, key) as System.Collections.ICollection;
            return value == null ? 0 : value.Count;
        }
    }
}
