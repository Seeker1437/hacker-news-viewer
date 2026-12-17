# Assignment

The coding challenge this repository answers, as received. The email's greeting and sign-off are left out. Nothing else is changed.

## Challenge Overview

Using the Hacker News API, create a solution that allows users to view the newest stories from the feed.

Your solution should include an Angular front-end application that communicates with a C# .NET Core RESTful API.

Hacker News API: https://github.com/HackerNews/API

## Front-End Requirements (Angular)

Your front-end UI should include:

* A list displaying the newest stories
* Each story should include:
   * The title
   * A link to the news article (note that some stories may not include a hyperlink)
* A search feature that allows users to filter or find stories
* A paging mechanism (displaying 200 stories on a single page is a bit much!)
* Automated tests for your code

## Back-End Requirements (C# .NET Core API)

Your back-end API should include:

* Use of dependency injection (since it's built in, we encourage you to leverage it)
* Caching of the newest stories
* Automated tests for your code

While an Angular-only solution could work for this scenario, we specifically want to see your C# and .NET Core experience in action.

## Agentic AI Tool Usage (Required)

As part of this coding challenge, the use of AI-assisted development tools is required.

Modern software development increasingly involves engineers working in partnership with AI systems. This exercise is designed to evaluate how effectively you can collaborate with AI as part of your workflow.

### What This Means

You are expected to actively use one or more AI tools (e.g., ChatGPT, Claude, GitHub Copilot, Cursor, Copilot Chat, etc.) while completing this challenge.

AI usage should be a deliberate and visible part of your process, including:

Planning & Design

* Breaking down the problem and clarifying requirements
* Designing front-end and back-end architecture

Implementation

* Generating or accelerating boilerplate code
* Writing Angular components, services, and tests
* Writing C#/.NET Core controllers, services, and tests

Debugging & Iteration

* Investigating errors or failed tests

Testing & Quality

* Generating test cases
* Validating edge cases (e.g., missing story URLs, paging behavior)

### README Requirement (Mandatory)

You must include a `README.md` file in your repository that outlines:

* Key prompts used during planning, coding, and debugging
* How AI suggestions were:
   * Accepted
   * Modified
   * Rejected

## Expectations and Accountability

While AI usage is required, the following expectations still apply:

* You own the final solution
   * You should understand the code you submit
   * You should be able to explain why the solution works
* Engineering judgment matters
   * AI suggestions should be evaluated, not blindly accepted
   * You are expected to refine or improve AI-generated output

## Submission Instructions

* Place your final solution in a GitHub repository and send us the link for review
* If possible, deploy your solution to an Azure Web App and share the URL
   * Azure offers free trial options, so there should be no cost

## Submissions Will Not Be Considered If

* The provided GitHub repository cannot be cloned
* The solution does not compile locally
* The application does not run or fails to meet requirements
* Automated tests do not run or pass
* The solution contains plagiarized code

## Evaluation Criteria

Your submission will be evaluated based on:

* Elegance and structure of the design
* Clarity and readability of the code
* Effective use of automated testing (unit and integration)
* Demonstrated understanding of:
   * ASP.NET Core
   * Angular
   * C#
   * TypeScript
   * Dependency injection
* Effectiveness in partnering with AI tools
* Ability to validate and reason about AI-generated output
