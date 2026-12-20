namespace ABook.Agents;

/// <summary>
/// JSON schemas for structured output from planning agents. Used with CreateJsonSchemaFormat
/// to constrain the LLM response shape and prevent type mismatches (e.g., object vs array).
/// Local servers enforce the properties in this order: keep it the order in which the prompt asks for them.
/// </summary>
internal static class JsonSchemas
{
    public const string StoryBible = """
        {
          "type": "object",
          "properties": {
            "settingDescription": { "type": "string" },
            "timePeriod": { "type": "string" },
            "themes": { "type": "string" },
            "toneAndStyle": { "type": "string" },
            "worldRules": { "type": "string" },
            "notes": { "type": "string" }
          },
          "required": ["settingDescription", "timePeriod", "themes", "toneAndStyle", "worldRules", "notes"],
          "additionalProperties": false
        }
        """;

    public const string Characters = """
        {
          "type": "array",
          "items": {
            "type": "object",
            "properties": {
              "name": { "type": "string" },
              "role": { "type": "string" },
              "physicalDescription": { "type": "string" },
              "personality": { "type": "string" },
              "backstory": { "type": "string" },
              "goalMotivation": { "type": "string" },
              "arc": { "type": "string" },
              "birthDate": { "type": ["string", "null"] },
              "firstAppearanceChapterNumber": { "type": ["integer", "null"] },
              "notes": { "type": "string" }
            },
            "required": ["name", "role"],
            "additionalProperties": false
          }
        }
        """;

    public const string PlotThreads = """
        {
          "type": "array",
          "items": {
            "type": "object",
            "properties": {
              "name": { "type": "string" },
              "description": { "type": "string" },
              "type": { "type": "string" },
              "introducedChapterNumber": { "type": ["integer", "null"] },
              "resolvedChapterNumber": { "type": ["integer", "null"] },
              "status": { "type": "string" }
            },
            "required": ["name", "type"],
            "additionalProperties": false
          }
        }
        """;

    public const string ChapterOutlines = """
        {
          "type": "array",
          "items": {
            "type": "object",
            "properties": {
              "number": { "type": "integer" },
              "title": { "type": "string" },
              "outline": { "type": "string" },
              "povCharacter": { "type": ["string", "null"] },
              "charactersInvolved": { "type": "array", "items": { "type": "string" } },
              "plotThreads": { "type": "array", "items": { "type": "string" } },
              "foreshadowingNotes": { "type": ["string", "null"] },
              "payoffNotes": { "type": ["string", "null"] },
              "mustInclude": { "type": "array", "items": { "type": "string" } },
              "innerLine": { "type": ["string", "null"] },
              "keepOut": { "type": ["string", "null"] },
              "storyDate": { "type": ["string", "null"] },
              "chapters": { "type": ["integer", "null"] }
            },
            "required": ["number", "title", "outline"],
            "additionalProperties": false
          }
        }
        """;

    /// <summary>The chapters one section is broken down into, in order.</summary>
    public const string SectionBreakdown = """
        {
          "type": "array",
          "items": {
            "type": "object",
            "properties": {
              "title": { "type": "string" },
              "outline": { "type": "string" },
              "povCharacter": { "type": ["string", "null"] },
              "charactersInvolved": { "type": "array", "items": { "type": "string" } },
              "plotThreads": { "type": "array", "items": { "type": "string" } },
              "foreshadowingNotes": { "type": ["string", "null"] },
              "payoffNotes": { "type": ["string", "null"] },
              "mustInclude": { "type": "array", "items": { "type": "string" } },
              "innerLine": { "type": ["string", "null"] },
              "keepOut": { "type": ["string", "null"] },
              "storyDate": { "type": ["string", "null"] }
            },
            "required": ["title", "outline"],
            "additionalProperties": false
          }
        }
        """;

    public const string CharacterVisuals = """
        {
          "type": "array",
          "items": {
            "type": "object",
            "properties": {
              "name": { "type": "string" },
              "visualPrompt": { "type": "string" },
              "usualOutfit": { "type": "string" }
            },
            "required": ["name", "visualPrompt", "usualOutfit"],
            "additionalProperties": false
          }
        }
        """;

    public const string ChapterIllustrations = """
        {
          "type": "object",
          "properties": {
            "illustrations": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "paragraphNumber": { "type": "integer" },
                  "anchorText": { "type": "string" },
                  "caption": { "type": "string" },
                  "characters": { "type": "array", "items": { "type": "string" } },
                  "focusCharacter": { "type": "string" },
                  "assets": {
                    "type": "array",
                    "items": {
                      "type": "object",
                      "properties": {
                        "name": { "type": "string" },
                        "kind": { "type": "string", "enum": ["object", "outfit", "location", "creature", "vehicle", "other"] },
                        "description": { "type": "string" }
                      },
                      "required": ["name", "kind", "description"],
                      "additionalProperties": false
                    }
                  },
                  "prompt": { "type": "string" },
                  "negativePrompt": { "type": "string" },
                  "orientation": { "type": "string", "enum": ["portrait", "landscape", "square"] }
                },
                "required": ["paragraphNumber", "anchorText", "caption", "characters", "focusCharacter", "assets", "prompt", "negativePrompt", "orientation"],
                "additionalProperties": false
              }
            }
          },
          "required": ["illustrations"],
          "additionalProperties": false
        }
        """;

    public const string Cover = """
        {
          "type": "object",
          "properties": {
            "characters": { "type": "array", "items": { "type": "string" } },
            "focusCharacter": { "type": "string" },
            "assets": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "kind": { "type": "string", "enum": ["object", "outfit", "location", "creature", "vehicle", "other"] },
                  "description": { "type": "string" }
                },
                "required": ["name", "kind", "description"],
                "additionalProperties": false
              }
            },
            "prompt": { "type": "string" },
            "negativePrompt": { "type": "string" },
            "orientation": { "type": "string", "enum": ["portrait", "landscape", "square"] }
          },
          "required": ["characters", "focusCharacter", "assets", "prompt", "negativePrompt", "orientation"],
          "additionalProperties": false
        }
        """;

    public const string ChapterSummary = """
        {
          "type": "object",
          "properties": {
            "summary": { "type": "string" },
            "facts": { "type": "array", "items": { "type": "string" } },
            "inner": { "type": "string" },
            "relationships": { "type": "string" },
            "state": { "type": "string" },
            "threadsAdvanced": { "type": "array", "items": { "type": "string" } },
            "setups": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "description": { "type": "string" }
                },
                "required": ["name", "description"],
                "additionalProperties": false
              }
            },
            "newCharacters": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "role": { "type": "string", "enum": ["Protagonist", "Antagonist", "Supporting", "Minor"] },
                  "description": { "type": "string" }
                },
                "required": ["name", "role", "description"],
                "additionalProperties": false
              }
            },
            "threadChanges": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "status": { "type": "string", "enum": ["Active", "Resolved", "Dormant"] },
                  "note": { "type": "string" }
                },
                "required": ["name", "status", "note"],
                "additionalProperties": false
              }
            },
            "stateChanges": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "change": { "type": "string" }
                },
                "required": ["name", "change"],
                "additionalProperties": false
              }
            },
            "dropChanges": { "type": "array", "items": { "type": "string" } }
          },
          "required": ["summary", "facts", "newCharacters", "threadChanges", "stateChanges", "inner", "relationships", "state", "threadsAdvanced", "setups", "dropChanges"],
          "additionalProperties": false
        }
        """;

    public const string StyleSheet = """
        {
          "type": "object",
          "properties": {
            "style": { "type": "string" },
            "portraitFraming": { "type": "string" },
            "negativePrompt": { "type": "string" }
          },
          "required": ["style", "portraitFraming", "negativePrompt"],
          "additionalProperties": false
        }
        """;
}
