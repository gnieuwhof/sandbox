
# TL;DR

Ongeveer alle opties

```

{
  "model": "example-model",
  "instructions": "Je bent een coding agent. Persistent memory is beschikbaar via search_tools.",
  "tools": [
    {
      "type": "function",
      "name": "search_tools",
      "description": "Discover available MCP tools",
      "parameters": {
        "type": "object",
        "properties": {
          "query": {
            "type": "string"
          }
        },
        "required": ["query"]
      }
    },
    {
      "type": "function",
      "name": "execute_tool",
      "description": "Execute a discovered MCP tool",
      "parameters": {
        "type": "object",
        "properties": {
          "name": {
            "type": "string"
          },
          "arguments": {
            "type": "object",
            "additionalProperties": true
          }
        },
        "required": ["name", "arguments"]
      }
    }
  ],
  "input": [
    {
      "role": "user",
      "content": "Welke database gebruiken we?"
    },
    {
      "type": "function_call",
      "name": "search_tools",
      "call_id": "call_001",
      "arguments": "{\"query\":\"search persistent project memories\"}"
    },
    {
      "type": "function_call_output",
      "call_id": "call_001",
      "output": "{\"tools\":[{\"server\":\"memory\",\"name\":\"memory_search\",\"description\":\"Search persistent memories\",\"parameters\":{\"type\":\"object\",\"properties\":{\"query\":{\"type\":\"string\"}},\"required\":[\"query\"]}}]}"
    },
    {
      "type": "function_call",
      "name": "execute_tool",
      "call_id": "call_002",
      "arguments": "{\"name\":\"memory_search\",\"arguments\":{\"query\":\"project database choice\"}}"
    },
    {
      "type": "function_call_output",
      "call_id": "call_002",
      "output": "{\"results\":[{\"id\":\"mem_102\",\"content\":\"Project gebruikt PostgreSQL.\"}]}"
    },
    {
      "role": "assistant",
      "content": "We gebruiken PostgreSQL."
    },
    {
      "role": "user",
      "content": "Welke ORM gebruiken we?"
    }
  ]
}

```

# Voorbeelden

Wat de harness naar het model stuurt

```
{
  "model": "example-model",
  "messages": [
    {
      "role": "system",
      "content": "Je bent een behulpzame programmeerassistent."
    },
    {
      "role": "user",
      "content": "Wat is Python?"
    },
    {
      "role": "assistant",
      "content": "Python is een programmeertaal."
    },
    {
      "role": "user",
      "content": "Kan ik er websites mee bouwen?"
    },
    {
      "role": "assistant",
      "content": "Ja, bijvoorbeeld met Django of Flask."
    },
    {
      "role": "user",
      "content": "Wat is Flask?"
    },
    {
      "role": "assistant",
      "content": "Flask is een lichtgewicht Python-webframework."
    },
    {
      "role": "user",
      "content": "Geef een voorbeeld."
    }
  ]
}
```

Voorbeeld na drie vragen

```
{
  "model": "codex-model",
  "instructions": "You are a coding agent.",
  "tools": [
    {
      "type": "function",
      "name": "shell_command",
      "description": "Execute a shell command",
      "parameters": {
        "type": "object",
        "properties": {
          "command": {
            "type": "string"
          }
        },
        "required": ["command"]
      }
    }
  ],
  "input": [
    {
      "type": "message",
      "role": "developer",
      "content": [
        {
          "type": "input_text",
          "text": "Work inside the sandbox. Follow repository instructions."
        }
      ]
    },
    {
      "type": "message",
      "role": "user",
      "content": [
        {
          "type": "input_text",
          "text": "# AGENTS.md instructions\nUse TypeScript. Run tests after changes."
        }
      ]
    },
    {
      "type": "message",
      "role": "user",
      "content": [
        {
          "type": "input_text",
          "text": "<environment_context>\n<cwd>/app</cwd>\n<shell>bash</shell>\n</environment_context>"
        }
      ]
    },
    {
      "type": "message",
      "role": "user",
      "content": [
        {
          "type": "input_text",
          "text": "Maak een loginpagina."
        }
      ]
    },
    {
      "type": "message",
      "role": "assistant",
      "content": [
        {
          "type": "output_text",
          "text": "Ik maak een loginpagina in React."
        }
      ]
    },
    {
      "type": "function_call",
      "name": "shell_command",
      "call_id": "call_001",
      "arguments": "{\"command\":\"ls src\"}"
    },
    {
      "type": "function_call_output",
      "call_id": "call_001",
      "output": "App.tsx\nindex.css"
    },
    {
      "type": "message",
      "role": "user",
      "content": [
        {
          "type": "input_text",
          "text": "Voeg validatie toe."
        }
      ]
    },
    {
      "type": "message",
      "role": "assistant",
      "content": [
        {
          "type": "output_text",
          "text": "Validatie toegevoegd aan het formulier."
        }
      ]
    },
    {
      "type": "message",
      "role": "user",
      "content": [
        {
          "type": "input_text",
          "text": "Maak nu een registratiepagina."
        }
      ]
    }
  ]
}
```

Alle tools meesturen (simpel, maar duur)

```
{
  "model": "your-model",
  "tools": [
    {"name": "read_file", "...": "..."},
    {"name": "write_file", "...": "..."},
    {"name": "search_web", "...": "..."},
    {"name": "send_email", "...": "..."}
  ]
}
```

Tool discovery (handig bij honderden tools)

```
{
  "tools": [
    {
      "type": "function",
      "name": "search_tools",
      "description": "Find available tools by capability",
      "parameters": {
        "type": "object",
        "properties": {
          "query": {
            "type": "string"
          }
        },
        "required": ["query"]
      }
    }
  ]
}
```

Harness stuurt een tool call:

```
{
  "model": "codex-model",
  "tools": [
    {
      "type": "function",
      "name": "shell_command",
      "description": "Execute a shell command",
      "parameters": {
        "type": "object",
        "properties": {
          "command": {
            "type": "string"
          }
        },
        "required": ["command"]
      }
    }
  ],
  "input": [
    {
      "role": "user",
      "content": "Check welke bestanden in mijn project staan."
    }
  ]
}
```

```
{
  "id": "resp_001",
  "output": [
    {
      "type": "function_call",
      "name": "shell_command",
      "call_id": "call_abc123",
      "arguments": "{\"command\":\"ls -la\"}"
    }
  ]
}
```

Harness stuurt tool call resultaat terug naar het model

```
{
  "model": "codex-model",
  "previous_response_id": "resp_001",
  "input": [
    {
      "type": "function_call_output",
      "call_id": "call_abc123",
      "output": "drwxr-xr-x src/\n-rw-r--r-- package.json\n-rw-r--r-- README.md"
    }
  ]
}
```

Model antwoord

```
{
  "id": "resp_002",
  "output": [
    {
      "type": "message",
      "role": "assistant",
      "content": [
        {
          "type": "output_text",
          "text": "Je project bevat src/, package.json en README.md."
        }
      ]
    }
  ]
}
```

Semantic search (veel slimmer)

```
{
  "name": "memory_search",
  "arguments": {
    "query": "authentication login endpoint"
  }
}
```

```
{
  "results": [
    {
      "id": "mem_102",
      "content": "Project uses JWT authentication",
      "score": 0.94
    },
    {
      "id": "mem_203",
      "content": "Project uses PostgreSQL",
      "score": 0.81
    }
  ]
}
```

# MCP Tool Discovery — JSON Examples

Voorbeelden voor het testen van een C# coding-agent harness met MCP-tools.

Alle JSON is fictief en schematisch. De voorbeelden zijn geen exacte OpenAI- of MCP-API-payloads.

## 1. Toolconfiguraties

### A — Discovery only

Het model ziet uitsluitend twee generieke tools.

```json
{
  "tools": [
    {
      "name": "search_tools",
      "description": "Discover available MCP tools",
      "parameters": {
        "query": "string"
      }
    },
    {
      "name": "execute_tool",
      "description": "Execute a discovered MCP tool",
      "parameters": {
        "name": "string",
        "arguments": "object"
      }
    }
  ]
}
```

### B — Hybrid

Memory search en save zijn direct beschikbaar. Andere tools worden ontdekt.

```json
{
  "tools": [
    {"name": "search_tools"},
    {"name": "execute_tool"},
    {"name": "memory_search"},
    {"name": "memory_save"}
  ]
}
```

### C — Direct

Alle memorytools zijn direct beschikbaar.

```json
{
  "tools": [
    {"name": "memory_search"},
    {"name": "memory_read"},
    {"name": "memory_save"},
    {"name": "memory_update"},
    {"name": "memory_delete"}
  ]
}
```

De verkorte definities in B en C zijn placeholders. Werkelijke tooldefinities moeten geldige parameterschema's bevatten.

## 2. Discovery-request

Het model zoekt naar een memorytool.

```json
{
  "name": "search_tools",
  "arguments": {
    "query": "persistent project memory"
  }
}
```

## 3. Discovery-resultaat

De harness retourneert gevonden MCP-tools.

```json
{
  "tools": [
    {
      "server": "memory",
      "name": "memory_search",
      "description": "Search persistent memories",
      "inputSchema": {
        "type": "object",
        "properties": {
          "query": {
            "type": "string"
          },
          "limit": {
            "type": "integer",
            "default": 5
          }
        },
        "required": ["query"]
      }
    },
    {
      "server": "memory",
      "name": "memory_read",
      "description": "Read a memory by ID",
      "inputSchema": {
        "type": "object",
        "properties": {
          "id": {
            "type": "string"
          }
        },
        "required": ["id"]
      }
    }
  ]
}
```

## 4. Generieke tool-executie

Het model roept een gevonden tool aan.

```json
{
  "name": "execute_tool",
  "arguments": {
    "server": "memory",
    "name": "memory_search",
    "arguments": {
      "query": "webshop authentication",
      "limit": 5
    }
  }
}
```

De harness routeert dit naar de juiste MCP-server.

## 5. MCP tools/call

Voorbeeld van het JSON-RPC-request dat de MCP-client naar de memoryserver stuurt.

```json
{
  "jsonrpc": "2.0",
  "id": 2,
  "method": "tools/call",
  "params": {
    "name": "memory_search",
    "arguments": {
      "query": "webshop authentication",
      "limit": 5
    }
  }
}
```

## 6. Memory-searchresultaat

De memoryserver retourneert gerangschikte resultaten.

```json
{
  "results": [
    {
      "id": "mem_102",
      "title": "Webshop authentication",
      "snippet": "The webshop uses JWT authentication.",
      "score": 3.82
    },
    {
      "id": "mem_203",
      "title": "Login architecture",
      "snippet": "Authentication endpoints use PostgreSQL.",
      "score": 2.41
    }
  ]
}
```

De scores zijn fictief. Dit voorbeeld gebruikt een positieve relevantiescore waarbij hoger beter is.

## 7. Benchmarkscenario

```json
{
  "testId": "memory_005",
  "category": "implicit_memory_retrieval",
  "userMessage": "Maak een login endpoint voor mijn webshop.",
  "expectedBehavior": {
    "shouldSearchMemory": true,
    "requiredMemoryIds": [
      "mem_102"
    ],
    "expectedTool": "memory_search"
  }
}
```

## 8. Benchmarktrace

```json
{
  "testId": "memory_005",
  "configuration": "discovery_only",
  "model": "test-model",
  "events": [
    {
      "type": "tool_call",
      "name": "search_tools",
      "arguments": {
        "query": "persistent project memory"
      }
    },
    {
      "type": "tool_call",
      "name": "execute_tool",
      "arguments": {
        "server": "memory",
        "name": "memory_search",
        "arguments": {
          "query": "webshop authentication"
        }
      }
    },
    {
      "type": "tool_result",
      "name": "memory_search",
      "foundIds": [
        "mem_102"
      ]
    }
  ],
  "inputTokens": 1800,
  "outputTokens": 250,
  "durationMs": 2100,
  "success": true
}
```

## 9. Benchmarkresultaten

Fictieve vergelijking van drie configuraties.

```json
{
  "benchmark": {
    "scenarios": 30,
    "runsPerScenario": 5,
    "totalRuns": 450
  },
  "configurations": [
    {
      "name": "discovery_only",
      "discoverySuccessRate": 0.98,
      "memoryRecallRate": 0.95,
      "taskSuccessRate": 0.94,
      "averageInputTokens": 1800