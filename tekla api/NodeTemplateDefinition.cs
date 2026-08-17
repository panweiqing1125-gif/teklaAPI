using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace tekla_api
{
    public class NodeTemplateDefinition
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string Version { get; set; }
        public string TeklaPluginName { get; set; }
        public List<NodeInputDefinition> Inputs { get; set; } = new List<NodeInputDefinition>();
        public List<NodeParameterDefinition> Parameters { get; set; } = new List<NodeParameterDefinition>();
        public List<NodeBuildingBlockDefinition> BuildingBlocks { get; set; } = new List<NodeBuildingBlockDefinition>();
        public List<string> RulePacks { get; set; } = new List<string>();
        public List<NodeSemanticReferenceDefinition> SemanticReferences { get; set; } = new List<NodeSemanticReferenceDefinition>();
        public List<NodeConstructionBindingDefinition> ConstructionBindings { get; set; } = new List<NodeConstructionBindingDefinition>();
    }

    public class NodeInputDefinition
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string ObjectType { get; set; }
        public string Role { get; set; }
    }

    public class NodeParameterDefinition
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string TeklaAttribute { get; set; }
        public string Group { get; set; }
        public string ValueType { get; set; }
        public string Unit { get; set; }
        public decimal DefaultValue { get; set; }
        public decimal Minimum { get; set; }
        public decimal Maximum { get; set; }
        public decimal Increment { get; set; }
        public int DecimalPlaces { get; set; }
    }

    public class NodeBuildingBlockDefinition
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public bool Implemented { get; set; }
    }

    public class NodeSemanticReferenceDefinition
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string ReferenceType { get; set; }
        public string Source { get; set; }
        public string Status { get; set; }
        public string ReviewNote { get; set; }
    }

    public class NodeConstructionBindingDefinition
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string Action { get; set; }
        public string Output { get; set; }
        public List<string> Inputs { get; set; } = new List<string>();
        public List<string> References { get; set; } = new List<string>();
        public List<string> RuleIds { get; set; } = new List<string>();
        public string Status { get; set; }
    }

    public class NodeCatalogDefinition
    {
        public List<NodeCatalogItemDefinition> Items { get; set; } = new List<NodeCatalogItemDefinition>();
    }

    public class NodeCatalogItemDefinition
    {
        public string Id { get; set; }
        public string Category { get; set; }
        public string DisplayName { get; set; }
        public string ConnectionType { get; set; }
        public string Status { get; set; }
        public string Note { get; set; }
    }

    public class PropertyEnumerationCatalog
    {
        public List<PropertyEnumerationDefinition> Enumerations { get; set; } = new List<PropertyEnumerationDefinition>();
    }

    public class PropertyEnumerationDefinition
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string AppliesTo { get; set; }
        public string Status { get; set; }
        public List<string> Values { get; set; } = new List<string>();
    }

    public class NodeRulePack
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string Scope { get; set; }
        public List<NodeRuleDefinition> Rules { get; set; } = new List<NodeRuleDefinition>();
    }

    public class NodeRuleDefinition
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string Rule { get; set; }
        public string Source { get; set; }
        public string Status { get; set; }
        public string ReviewNote { get; set; }
    }

    public static class NodeTemplateLoader
    {
        public static NodeTemplateDefinition Load(string templateId)
        {
            string path = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Templates",
                templateId + ".json"
            );

            if (!File.Exists(path))
            {
                throw new FileNotFoundException("未找到节点模板文件。", path);
            }

            NodeTemplateDefinition template = JsonConvert.DeserializeObject<NodeTemplateDefinition>(File.ReadAllText(path));

            if (template == null || string.IsNullOrWhiteSpace(template.Id))
            {
                throw new InvalidDataException("节点模板内容无效。");
            }

            return template;
        }
    }

    public static class NodeRulePackLoader
    {
        public static List<NodeRuleDefinition> LoadRules(IEnumerable<string> rulePackIds)
        {
            List<NodeRuleDefinition> rules = new List<NodeRuleDefinition>();

            foreach (string rulePackId in rulePackIds)
            {
                string path = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "RulePacks",
                    rulePackId + ".json"
                );

                if (!File.Exists(path))
                {
                    throw new FileNotFoundException("未找到节点规则包文件。", path);
                }

                NodeRulePack pack = JsonConvert.DeserializeObject<NodeRulePack>(File.ReadAllText(path));

                if (pack == null || string.IsNullOrWhiteSpace(pack.Id))
                {
                    throw new InvalidDataException("节点规则包内容无效：" + rulePackId);
                }

                rules.AddRange(pack.Rules);
            }

            return rules;
        }
    }

    public static class NodeCatalogLoader
    {
        public static NodeCatalogDefinition LoadNodeCatalog()
        {
            return LoadCatalog<NodeCatalogDefinition>("node_catalog.json");
        }

        public static PropertyEnumerationCatalog LoadPropertyEnumerations()
        {
            return LoadCatalog<PropertyEnumerationCatalog>("property_enumerations.json");
        }

        private static T LoadCatalog<T>(string fileName)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Catalogs", fileName);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Catalog data file was not found.", path);
            }

            T catalog = JsonConvert.DeserializeObject<T>(File.ReadAllText(path));
            if (catalog == null)
            {
                throw new InvalidDataException("Catalog data is invalid: " + fileName);
            }

            return catalog;
        }
    }
}
