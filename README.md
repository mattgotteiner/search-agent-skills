# Azure AI Search Agent Skills for VS Code

This repository demonstrates [VS Code Agent Skills](https://code.visualstudio.com/docs/copilot/customization/agent-skills) for working with Azure AI Search. Agent Skills are folders of instructions, scripts, and resources that GitHub Copilot can load when relevant to perform specialized tasks.

## What are Agent Skills?

Agent Skills is an [open standard](https://agentskills.io/) that works across multiple AI agents, including GitHub Copilot in VS Code, GitHub Copilot CLI, and GitHub Copilot coding agent. Unlike custom instructions that primarily define coding guidelines, skills enable specialized capabilities and workflows that can include scripts, examples, and other resources.

**Skills in this repository:**
- **azure-cli** - Execute Azure CLI commands to manage Azure resources and get access tokens
- **azure-search-rest** - Expert guidance for Azure AI Search REST API operations (indexes, documents, knowledge bases)
- **rest-http-caller** - Make HTTP/REST API calls using a C# script

## Getting Started

1. Enable Agent Skills in VS Code: Set `chat.useAgentSkills` to `true` in your settings
2. The skills in `.github/skills/` will automatically be available to GitHub Copilot
3. Follow the tutorial below to try out the skills with sample data

Learn more: [VS Code Agent Skills Documentation](https://code.visualstudio.com/docs/copilot/customization/agent-skills)

---

## Tutorial: Earth at Night Knowledge Base

> **Note:** The `documents.json` file is large (~13.8 MB, 194 documents). When reading this file, use PowerShell commands like `Get-Content -Raw | ConvertFrom-Json` rather than tools that may truncate the output.

> **Data Source:** The `documents.json` file contains pre-processed page chunks and embeddings from NASA's [Earth at Night](https://www.nasa.gov/stem-content/earth-at-night-e-book/) e-book, sourced from the [Azure AI Search Sample Data](https://github.com/Azure-Samples/azure-search-sample-data/tree/main/nasa-e-book) repository.

This tutorial walks you through creating an Azure AI Search Knowledge Base on top of the "Earth at Night" sample data that you can chat with. Starting from a `documents.json` file containing pre-processed page chunks and embeddings, you'll build a complete agentic retrieval system.

## Prerequisites

- Azure AI Search service deployed
- Azure OpenAI service with embedding and chat models deployed
- A `.env` file with the following variables:
  - `AZURE_SEARCH_SERVICE` - Your Azure Search service name
  - `AZURE_FOUNDRY_SERVICE_ENDPOINT` - Your Azure OpenAI endpoint
  - `AZURE_OPENAI_EMBEDDING_DEPLOYMENT` - Embedding model deployment name
  - `AZURE_OPENAI_GPT_DEPLOYMENT` - Chat model deployment name

---

## Step 1: Create the Index Schema

First, you need to create an `index.json` file that defines the schema for your Azure Search index. This schema must match the structure of your `documents.json` file.

**Prompt:**

> Read the `documents.json` file and create an `index.json` file for the Azure Search Create Index REST API. The schema should match the document structure in documents.json so it can be used with the REST caller skill to upload documents.
>
> Read the Azure OpenAI account name from the `.env` file (AZURE_FOUNDRY_SERVICE_ENDPOINT) and create a vectorizer in the vector search profile for that account using the embedding deployment specified in AZURE_OPENAI_EMBEDDING_DEPLOYMENT. Assume the model name is the same as the deployment name.

**Expected Output:**

An `index.json` file with:
- Fields matching your document structure (`id`, `page_chunk`, `page_embedding_text_3_large`, `page_number`)
- Vector search configuration with HNSW algorithm
- A vectorizer configured to use your Azure OpenAI embedding model for integrated vectorization

---

## Step 2: Create the Index in Azure Search

Now that you have the index schema, create the actual index in your Azure Search service.

**Prompt:**

> Create the index in Azure Search using the REST caller skill with the `index.json` file. Use the service name from the `.env` file (AZURE_SEARCH_SERVICE) and authenticate using a bearer token.

**Expected Output:**

A successful `201 Created` response from Azure Search confirming the index was created with:
- All fields configured correctly
- Vector search profile with HNSW algorithm
- Azure OpenAI vectorizer for integrated vectorization

---

## Step 3: Upload Documents to the Index

With the index created, upload the documents from `documents.json` to populate the search index.

**Important:** The `documents.json` file contains a raw JSON array of documents. Azure Search's Index Documents API expects a wrapper object with a `value` array, where each document includes a `@search.action` field. The REST caller skill needs to transform the data before uploading.

**Prompt:**

> Upload the documents from `documents.json` to the `earth-at-night` index using the REST caller skill. Use bearer token authentication.

**Expected Output:**

A successful `200 OK` response with status for each document:
- All 194 documents uploaded with `statusCode: 201`
- Each document showing `"status": true` and `"errorMessage": null`

**Verification - Test Search:**

After uploading, verify the index is working by testing both full-text and hybrid search:

> Test search on the earth-at-night index. Try a full-text search for "city lights" and a hybrid search using the vector field.

**Expected Search Results:**

- **Document Count:** 194 documents in the index
- **Full-Text Search:** Returns relevant pages about city lights, power outages, urban areas
- **Hybrid Search:** Uses the integrated vectorizer to convert text queries to embeddings automatically, returning semantically similar results

---

## Step 4: Create Knowledge Base for Agentic Retrieval

Now create a knowledge base that enables agentic retrieval with LLM-powered answer synthesis. This involves creating a knowledge source that points to the index, and a knowledge base that combines the source with a chat model.

**Prompt:**

> Create a minimal reasoning effort knowledge base with answer synthesis enabled using the OpenAI account and GPT model from the `.env` file on the search service, with a single search index knowledge source using the same name as the index.

**Expected Output:**

Two new JSON files created:

1. **`knowledge-source.json`** - Defines where to retrieve data from:
   - Points to the `earth-at-night` search index
   - Specifies `page_chunk` and `page_number` as source data fields
   - References the semantic configuration for ranking

2. **`knowledge-base.json`** - Combines sources with an LLM:
   - References the knowledge source by name
   - Configures Azure OpenAI chat model (from `AZURE_OPENAI_GPT_DEPLOYMENT`)
   - Sets `retrievalReasoningEffort` to `minimal` (no query planning)
   - Sets `outputMode` to `answerSynthesis` (LLM generates answers)

**REST API Calls:**

The agent will execute two PUT requests:

1. Create Knowledge Source:
   ```
   PUT https://{service}.search.windows.net/knowledgesources('earth-at-night')?api-version=2025-11-01-preview
   ```

2. Create Knowledge Base:
   ```
   PUT https://{service}.search.windows.net/knowledgebases('earth-at-night')?api-version=2025-11-01-preview
   ```

**Expected Response:**

- Knowledge Source: `201 Created` with `kind: searchIndex`
- Knowledge Base: `201 Created` with `outputMode: answerSynthesis` and `retrievalReasoningEffort: minimal`

**Verification - Test Retrieval:**

After creating the knowledge base, test agentic retrieval:

> Ask the earth-at-night knowledge base: "What causes city lights to appear brighter in satellite images?"

> **Note:** Since the knowledge base uses `minimal` reasoning effort, retrieval requests must use `intents` input instead of `messages` input. The `messages` input is only supported with `low` or `medium` reasoning effort, which enables query planning.

**Expected Retrieval Results:**

- A synthesized answer generated by the LLM based on retrieved content
- The response includes relevant context from the Earth at Night document
- Activity records show the retrieval operations performed

