# Copilot Instructions

See the [README](../README.md) for project documentation.

## Project Guidelines
- Get the user's explicit approval before making substantial changes, including database schema changes or migrations, architectural changes, or changes that span multiple components. Explain the proposed changes and their impact first, then wait for approval before editing. A bug report alone is not approval to implement a fix.
- All UI designs and visual changes must follow the [Prime UI design guide](../design.md).
- For World View, do not download GeoJSON files from the internet.
- When the user says "tooltips", they refer to custom country hover tooltips in the World View tab, not Bootstrap tooltips.
- Do not run tests after each change; use targeted verification when needed after completing the task.
- Keep frameworks and dependencies on the latest stable compatible versions.
- Prioritize performance.