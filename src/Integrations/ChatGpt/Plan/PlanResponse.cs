using System;
using System.Collections.Generic;
using System.Collections;
using System.IO;
using System.Text;

namespace NetworkMonitorApp
{
    internal static class PlanResponse
    {
        internal static string Model(TextReader reader)
        {
            Dictionary<string, object> root = (Dictionary<string, object>)PlanProtocol.Json.DeserializeObject(reader.ReadToEnd());
            IEnumerable models = root.ContainsKey("models") ? root["models"] as IEnumerable : null;
            if (models == null) throw new InvalidOperationException("ChatGPT did not return an available model list.");
            foreach (object item in models)
            {
                Dictionary<string, object> model = item as Dictionary<string, object>;
                if (model != null && PlanProtocol.GetString(model, "visibility") == "list" && !String.IsNullOrEmpty(PlanProtocol.GetString(model, "slug")))
                    return PlanProtocol.GetString(model, "slug");
            }
            throw new InvalidOperationException("No ChatGPT model is available for this account.");
        }

        internal static string Explanation(TextReader reader)
        {
            StringBuilder output = new StringBuilder();
            bool completed = false;
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                string data = line.Substring(5).Trim();
                if (data == "[DONE]") { completed = true; break; }
                Dictionary<string, object> item;
                try { item = PlanProtocol.Json.DeserializeObject(data) as Dictionary<string, object>; }
                catch { continue; }
                if (item == null) continue;
                string type = PlanProtocol.GetString(item, "type");
                if (type == "response.output_text.delta") output.Append(PlanProtocol.GetString(item, "delta"));
                else if (type == "response.completed") completed = true;
                else if (type == "error" || type == "response.failed")
                    throw new InvalidOperationException("ChatGPT could not complete the explanation. Local diagnosis remains available.");
                if (completed) break;
            }
            if (!completed) throw new InvalidOperationException("The ChatGPT response stream ended before completion.");
            return output.ToString().Trim();
        }
    }
}
