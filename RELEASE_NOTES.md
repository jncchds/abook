# Release Notes

## v0.8.2 — 2026-12-28

- feat(chapters): **targeted edits, merge and in-place editing** — click a paragraph on the chapter page to edit it there; `patch_chapter` (MCP, REST) replaces exact pieces of the text, all or none, and says which edit did not fit; **Merge with next** (chapter menu, MCP `merge_chapters`, REST) joins two chapters' text, outline, brief and summary and archives the second. Autonomous books now follow instructions given to ✍️ Write and 🖋 Edit prose over MCP and REST. Thanks to @happydays-cop for the idea (#5) and the pull request (#6)
- fix(chapters): **your own edits reach the next chapter** — before a chapter is written, every earlier chapter you edited is summarized and embedded as it reads now, once after the last edit, in both modes. Before, Autonomous books kept the old summary, a second edit in a row went unnoticed, and a restored chapter was missing from search
- fix(mcp): `update_chapter` saves a chapter version (the old text stays in the history) and embeds the new text

## v0.8.1 — 2026-12-20

- feat(plan): **chapter briefs** — chapters and sections have a list of details the text must include, the character's inner line, what to keep out, and a date in the story. The writer gets them as binding; the checker reports each detail as present, only touched on or missing, and missing ones are rewritten in (Autonomous) or proposed as a revision (book chat). Edit them on the web, in Telegram, over REST and MCP
- feat(plan): **outlines have no length limit** and are planned scene by scene; a plan cut off by the model's token limit is continued instead of lost. Breaking a section down keeps every agreed detail and says which ones it could not place
- feat(chat): the book chat writes the details you discuss into the chapter's brief (**Chapter brief** cards) instead of leaving them in the conversation
- fix(chat): long messages of yours are no longer cut to 1,500 characters when resent, and messages not yet in the running summary are no longer left out
- feat(continuity): after each chapter abook notes what the main characters carry inside and how their relationships stand, and the next chapter starts from it. See it on the chapter page, the Telegram chapter card, and per character on the Characters page
- feat(continuity): **birth dates and story dates** — ages are worked out and given to the writer and the checker. Dates are optional: the planner and the book chat fill them in only when the book or your notes give a date to count from
- feat(notes): **voice samples** — a new note kind for how the narration should sound in a range of chapters
- feat(series): a book based on another brings its characters, locations and open plot threads along (can be turned off), the writer knows how the previous book ended, and passages from earlier books are labelled with their title
- feat(plan): **plan review before writing** — before an Autonomous book's first chapter is written, one LLM call reads all outlines together for rushed changes of heart, repeated scenes, forgotten threads and dates that don't fit, corrects outlines where it can and reports the rest. On by default, can be turned off in Book Settings
- feat(plan): a brief shows which details are **the planner's ideas** (`~`) and which are yours; the checker is stricter on yours
- feat(check): a chapter is checked again after a creative rewrite in Autonomous books too, as in the book chat (one more LLM call for each rewritten chapter), and the check also looks at whether what the rewrite was asked for is done
- fix(chat): **a new section is no longer offered for breakdown when the chat plans its chapters itself** — the chat lists the chapters or suggests the breakdown, never both, and an open breakdown card is withdrawn once the section gets chapters
- fix(plan): **a plan the model ended too early is no longer taken as finished** — when it has fewer sections than the book's target, the planner is asked for the rest, and you are told if it still comes up short
- feat(telegram): **choose the file format when connecting a chat**, on the web and on the 🔗 Chats card, with a default per user in Settings → Telegram. New chats now get HTML unless you choose another; connected chats keep their format
- chore: `dotnet test` at the repository root runs the tests
- feat(writer): the default prompts ask for motives and feelings to lead the action, and the checker flags changes of heart nothing explains

## v0.8.0 — 2026-12-18

- refactor(llm): **all model and image-server calls now go through [Allm](https://github.com/jncchds/ALLM)**, the library extracted from abook and its sibling projects; abook's own provider clients are gone. Settings and stored embeddings keep working as they are. What changes in use:
  - a busy, rate-limited or briefly failing provider is retried up to 3 times before a call fails (a timeout is not: a slow local model would only start over)
  - a parameter or JSON schema the server refuses is dropped and the call repeated, instead of failing
  - token stats show the provider's own counts, reasoning included, instead of an estimate
  - Reasoning Effort "none" now really switches thinking off for Ollama and OpenAI models
  - building from source needs a GitHub token with `read:packages`, as Allm comes from GitHub Packages (README, "Build Docker Image"); the Docker Hub image needs nothing
  - provider errors say which provider failed and quote its own message
- fix(deps): `Microsoft.Bcl.Cryptography`, brought in by the sign-in package, raised to 10.0.16 (CVE-2026-128145, denial of service)
- fix(settings): a failed Ollama model download shows the error instead of "Done!"

## v0.7.8 — 2026-12-09

- fix(sections): **the section leads, never its chapter** — a chapter's title and outline no longer change its section, even when it is the section's only chapter (renaming or re-outlining a chapter used to carry over to its section). Editing a section's plan still changes its only chapter's too while the two are the same, so books planned one chapter per section keep working as before. The section no longer briefly takes the first chapter's plan when the book chat adds a section with its chapter

## v0.7.7 — 2026-12-09

- fix(sections): **a section and its first chapter can have different plans** — when the book chat adds a section with its own title and outline together with its chapter, the section now keeps its title and outline instead of taking the chapter's. A section of one chapter follows its chapter's plan only while the two agree; once set apart, each is edited on its own (editing such a section's plan edits the section, not its chapter), and the Chapters page shows it as a section box so its plan can be seen and edited

## v0.7.6 — 2026-12-08

- fix(summary): **a rewritten chapter no longer re-offers or contradicts what its first version left** — the chapter summary now sees what the book already records (characters with role and description, plot threads with their status, the changes recorded so far) and the suggestions still waiting for you, instead of bare names. A character the book knows under another form of the name ("Mara" for "Mara Voss") is no longer proposed as new, a setup is not proposed again as a second thread, a change already recorded is not proposed twice, and a change the earlier version recorded that the new text no longer shows is offered for removal (removed directly in Autonomous books). The first-appearance / resolved / introduced numbers the summary fills in now count sections, as they do everywhere else
- fix(docker): **the release image builds again** — the .NET packages are kept in the restore layer instead of a cache mount; CI brought the restore layer back from its layer cache while the mount started empty, so the publish step failed with NETSDK1064

- feat(structure): **nothing goes between written chapters any more** — a chapter or section can only be added, inserted or moved after the last written chapter, and written chapters (and sections holding them) never move, so nothing new can slip in before what the story already tells. Enforced in one place (the repository, `ChapterOrdering.KeepsWrittenPart`) for the web UI, the book chat, REST, MCP and Telegram; the book chat drops such suggestions with the reason, ⋔ Break down refuses a section that lies before a written chapter, and the web UI's ↑/↓ are disabled where the move would cross the written part. A re-plan (Plan Book) keeps written sections and their plans, and anything new it would place among them goes after them
- feat(writing): **less repetition** — abook now counts the wording the written chapters keep repeating (exact 3–6-word phrases used in several chapters, no LLM needed) and tells the writer not to use them again, with how the last five chapters began and ended so the next one starts and ends another way. The editor and the checker get the repeats found in the chapter at hand, counted (instead of a vague semantic search), the book chat can read the list (`repeated_phrases`), and the Overview page shows it under **Repeated wording**
- feat(writer): **fewer model tics** — the default writer prompt no longer asks for "immersive" prose (which invited a smell or a sound in every paragraph) and warns against reflexive sensory detail, "not X, but Y" reframes and narrating a character's change ("I was no longer…", "I had become…"); a character's arc is shown to the writer as the long-term direction, not something to resolve or announce in the chapter. Books with their own writer system prompt keep it
- feat(locations): **locations with their rules** — a new **Locations** page (🗺) keeps the book's places like the Characters page keeps its people: a description, the **rules** that always hold there and notes. A chapter that names a location sends its card to the writer, the editor and the pre-write check; the continuity checker gets every location's rules; the book chat lists them all, reads one on request (part `location`) and can propose `upsert_location` / `archive_location` (with undo). Also over REST (`api/books/{id}/locations`) and MCP (`list_locations`, `upsert_location`, `archive_location`); the change log and rewind cover them
- feat(consistency): **characters and places change over the book** — a card tells how a character or a location starts; a **change** records what is true of it from a chapter on. The writer, the editor and the pre-write check get the changes in effect at the chapter (the checker too, at the chapter it checks), with the rule that an earlier chapter showing the state before a change is not a contradiction — so legitimate development is no longer reported as a violation. The book chat lists every change (T1, T2 …), treats a forward-looking change as development rather than a conflict and proposes `add_change` / `archive_change` (with undo); after a chapter is written, the summary proposes the lasting changes it made. Edit them under **Changes over the book** on each character and location card, over REST (`api/books/{id}/changes`) and MCP; the Telegram character card lists them
- feat(book chat): **Intended** on a conflict — when the chat flags something you mean, mark it Intended (next to the conflict on the web, or the "✓ Intended: N" button in Telegram): it is saved as a note ("Intended (not a contradiction): …"), the chat no longer raises it and the checker treats it as canon
- feat(consistency): **the state carries forward** — the chapter summary now also records where things stand at the end of the chapter (who is where and with whom, injuries, possessions, who knows which secret, open threats), rolled forward from the previous chapter's; the writer and the pre-write check start the next chapter from it. **Autonomous books are summarized too**, and the new characters, plot-thread changes and character/location changes the summary finds are applied directly. Retrieved passages now come only from chapters before the one being written, edited or checked — never from later in the book
- feat(plot threads): **long-range goals** — a plot thread can now say where it is **heading** (payoff), with no fixed section: the planner, section breakdowns (which now see the open threads at all) and the writer steer toward it, and only an outline resolves it. The summary notes which threads each chapter moved, so the book chat and the breakdown flag threads quiet for 3+ sections, and the Plot Threads page shows where each last moved. Details a chapter plants for later are proposed as foreshadowing threads (added directly in Autonomous books). Payoff is also on REST and MCP
- feat(checker): **blocking or minor** — each issue the continuity checker finds is now blocking (it contradicts a world or location rule, an earlier chapter or where the story stands) or minor (a small slip, repetition, style). Autonomous runs fix blocking issues and grammar on their own and leave minor ones in the check report for you; in the book chat, minor fixes come last and are labelled "Minor:" so they are easy to skip
- build(docker): **faster, smaller, safer image** — the arm64 image is no longer built under emulation (the UI and the .NET publish run natively and cross-target), a UI change no longer rebuilds the .NET layer, npm and NuGet downloads are cached between builds, the build context leaves out git history, docs and tests, and the UI is type-checked inside the build. The runtime image is now chiseled (no shell or package manager) and runs as a non-root user; Npgsql no longer probes for GSSAPI, so the Kerberos library is gone too

## v0.7.4 — 2026-12-06

- feat(clarifications): **kinds and chapter ranges** — every clarification has a kind: a *memo* (goes with the premise), a *rule* (its own block the writer must never break, with a closing reminder; the checker reports breaking it), the *current state* (sent right before the chapter's outline) or *style* (next to tone and style). An optional range (from / to chapter, the whole book by default) limits a note to those chapters: while a chapter outside it is written, checked or edited, the note is not sent. Ranges follow their chapters when they move; a chapter inserted right next to a range offers to extend it (web confirm, book-chat card). Set them on the Clarifications page, in the book chat (`add_note` / `update_note` with kind, from, to) and through MCP
- feat(editor): **edits and revisions get the whole picture** — the premise with the chapter's notes, the chapter's and its section's plan, the Story Bible, the chapter's characters and plot threads, and its rules, state and style
- feat(writer): the section's outline also goes to the writer when a one-chapter section's plan was written differently from the chapter's
- feat(check): **no more limit of 6 fixes** — the checker reports every issue, fixes it by simple replacement whenever it can, and captions each fix in a few words; a fix whose quoted text is not found in the chapter goes into the revision instead of being dropped, and nothing abook proposes is ever dropped silently
- feat(chapters): **🧹 Clear** (web, Telegram `/clear N` and the chapter card) and **Clean rewrite** (web menu, Telegram `/cleanrewrite N [instructions]`) — clear a chapter back to its outline (the text stays in its version history, the summary and search passages go), or clear it and write it again without leaning on the old text
- fix(book chat): ✍️ Write and the other buttons no longer show their action as a suggestion first — it starts at once, the card stays as the record with undo
- fix(book chat): when the model's actions needed fixing, the chat shows its first answer instead of the "fixed the parameters" reply
- fix(telegram): `/write N` with instructions on the next line wrote nothing ("all chapters are written") — the number is now read whatever follows it

## v0.7.3 — 2026-12-02

- feat(sections): **a section can be split into any number of chapters** — the old limits (6 in the book chat and planning, 10 for ⋔ Break down) are gone; up to 10 is recommended, and the planner, the book chat and the web UI say so (the UI and Telegram warn above it). **Each section's planned chapter count is now shown and editable in place**: on the Chapters page (section header, and the card of a one-chapter section), on a one-chapter section's chapter page, in Telegram's chapter and section cards ("Chapters planned for the section"), and through MCP `update_section` / `list_sections`. ⋔ Break down uses the planned count by default
- feat(book chat): **a new section can come with its chapters in one reply** — "add a section … with chapters A, B and C" used to fail, because a section added in the same reply could not take chapters. Now the suggestions add the section, make its first chapter A (the section keeps its overall plan) and add B and C after it; applying them together gives the whole section. The chat model is told to list all the chapters this way
- fix(telegram): **posts no longer mention the person who wrote them** — when a book-chat message, a rewind notice or an "already answered by" reply names a Telegram user, the "@username" is shown as plain text instead of a mention that pings them
- fix(runs): **every step of a run now shows up live** in the web UI's run banner, the Studio and the Telegram status card — summarizing a chapter, planning illustrations, rendering them, breaking a section down, the checks and edits of Write Book were only shown after a reload before. The Studio names the step and its chapter ("Summarizing Ch. 3…"), and rewinding has a caption of its own
- fix(book chat): **a chapter is summarized once, from its final text** — a written or revised chapter is checked first, and when the check suggests fixes the summary waits until they are applied or rejected (write → check → fix → summarize, instead of summarizing before the check and again after the fixes). **A failed summary can be run again**: the message offers a "Summarize Chapter N again" card, and every written chapter of an Interactive book has 📝 Summarize again in its menu on the web and on its Telegram card

## v0.7.2 — 2026-11-30

- fix(telegram): **book-chat messages typed in one Telegram chat now appear in the book's other chats** — like messages typed on the web, they are posted with who wrote them and where (only the web's were shown before). The chat they were typed in doesn't get them back

## v0.7.1 — 2026-11-30

- fix(telegram): **a rewritten chapter's file no longer carries its old summary** — the file is still sent at once, without a summary, and its caption gets the new summary when the book chat writes it (it used to show the previous version's summary, and when the check found no issues that file was never replaced). A summary written from another version is never shown in a caption
- change(telegram): **export at every access level** — the status card's Export button and `/export` now work in Read chats and channels too (they needed Participate)

## v0.7.0 — 2026-11-30

- feat(i18n): **the interface in five languages — English, Українська, Русский, Polski, Deutsch**. Pick yours in Settings → Language (saved to your account) or under the sign-in form; *Automatic* follows the browser and falls back to English. Dates and numbers follow the language too
- feat(i18n): **agent prompts in the book's language** — every prompt (all agents, the book chat, checks, summaries, illustration planning) is written in each supported language, and a book whose language is one of them gets its prompts in it; any other language still works with the English prompts. Book Settings → Load Defaults shows the defaults in the book's language
- feat(i18n): **the agents talk to you in your language, the book stays in its own** — book-chat replies, conflict notes and suggestion labels, checker findings and fixes, the Editor's notes, outline-check contradictions and the planner's questions are in your interface language; prose, outlines, the Story Bible, characters, plot threads, summaries and captions stay in the book's language. New placeholder `{AUTHOR_LANGUAGE}` for custom prompts
- feat(i18n): **book language field with suggestions** — new books start in your interface language; the field (new book, Book Settings) suggests every supported language under its name in all five languages (*German*, *Deutsch*, *Німецька*, *Немецкий*, *Niemiecki* …) and warns when the language you type has no prompts (the agents then get English instructions). Telegram's new-book card and MCP `create_book` / `update_book` accept the same names
- change(db): **existing books' languages are normalised** — a migration stores any of the 25 recognised names (or a code such as `de`) under its listed spelling, so those books get prompts in their language; other values are left as they are
- fix(ui): the plot-thread form offered types and statuses the server does not know (Main, Open, Abandoned …); it now lists the real ones (Main plot, Subplot … / Active, Resolved, Dormant)
- feat(i18n): **everything abook writes for you is in your language** — agent progress and system notes, the checker's and Editor's reports, book-chat notes, suggestion labels and results, error messages, rewind moments, restart notices and the metadata export now come from translated catalogs (with real plural forms: «3 розділи», «5 глав», «2 rozdziały»). The web app sends its language with every request; agent runs use the book owner's language
- feat(telegram): **the bot speaks your language** — a chat or topic that follows a book uses its owner's language, the private chat uses your account's language (or your Telegram app's before you link one), and the command menu is registered in all five languages. Replies such as «відхилити 2» / «ablehnen 2» work like "reject 2"
- feat(i18n): **exported books are in the book's language** — chapter headings, the table of contents, the FB2 annotation labels and the HTML reader's buttons follow the book's language (English when abook has no texts for it)

## v0.6.0 — 2026-11-29

- feat(ui): **one chapter menu everywhere** — every chapter card on the Chapters page and the chapter page show the same actions: ✍️ Write / Rewrite on screen, and a **⋯** menu with 🖋 Edit prose, 🔍 Check, ⋔ Break down, 🎨 Plan / ▶ Render illustrations, ✎ Edit text and outline, 📜 Version history, ✂ Split in two, ↑ / ↓ Move, ＋ New section after, ＋ Chapter in this section, ↺ Clear text and 🗄 Archive. Before, the chapter page had no moves, inserts or breakdown, and the Chapters page had no Edit prose, history or illustrations. Sections of several chapters get ✍️ Write section plus a ⋯ menu (Check section, Edit the section plan, moves, Archive); the start-of-book insert moved into the ⋯ next to **+ Add**. Clearing asks the same question on both pages
- feat(ui): **planning pages put their buttons on the title's line** — Chapters, Characters, Plot Threads, Clarifications and Story Bible no longer have a separate row for Complete / Reopen / History / Clear under the title: they sit next to + Add and wrap under the title only when the screen is too narrow
- feat(ui): **cards fit phones** — on narrow screens cards stack their actions under the text instead of a tall column of buttons beside it, the ⋯ menu opens as a sheet from the bottom with large tap targets, outlines show three lines (tap to open the chapter), foreshadowing and payoff fold away, and chapter cards show their word count. Characters, plot threads and clarifications use the same pattern: ✎ Edit (or ♻ Restore) on the card, 📜 Version history and 🗄 Archive in ⋯
- feat: **🖋 Edit prose, 🔍 Check and ⋔ Break down work the same in both modes**, like ✍️ Write — one button and one endpoint each (`agent/edit/{chapterId}`, `agent/continuity?chapterId=|sectionId=`, `agent/breakdown/{sectionId}`), and the server picks the steps: Interactive books run them in the book chat (Edit prose is a revision — with your instructions, or a polish of the prose when there are none — checked afterwards and undoable; Check posts the fixes as suggestions; Break down brings the chapters as suggestions to apply together), Autonomous books run the Editor, the checker and the planner as before. Before, Interactive books had no Edit prose or Check outside the chat, and a breakdown added chapters without asking. The web UI, MCP (`edit_chapter` takes `instructions`, `run_continuity_check`, `break_down_section`) and Telegram all go through one service (`ChapterRunService`), so they refuse the same things with the same messages; Telegram chapter cards get **🖋 Edit prose**, and **🔍 Check section** shows for Interactive books too. The whole-manuscript check stays an Autonomous-book step
- fix(security): **every API route of a book is its owner's only** — a filter now checks ownership before every action under `api/books/{bookId}/…`. Before, a signed-in user could read another user's chapters (and their versions), characters, plot threads, Story Bible, sections and agent messages by id, and clear another book's agent messages; the character and plot-thread single-version endpoints had no check at all
- change(api): **unused endpoints removed** — `POST agent/plan/continue` and `agent/workflow/continue` (Plan Book and Write Book already continue; MCP keeps `continue_planning` / `continue_workflow`), `GET books/{id}/history[/{snapshotId}]`, and the single-version `GET characters/{id}/history/{versionId}` and `plot-threads/{id}/history/{versionId}` (the version lists carry the full versions)
- change(mcp): **`generate_book` is gone** — it duplicated `create_book` + `start_workflow` (and created the book its own way); `start_workflow`'s description now says what the workflow actually does
- fix(mcp): `answer_agent_question` no longer points to section-chat tools that don't exist
- fix(book chat): **the co-author no longer talks about "the pieces you've sent me"** — the chapter summaries, the book's record and the passages the app looks up for each message are now marked as abook's own record of the book (what has happened in it), not something the author sent, and the chat is told to speak of the book itself ("in Chapter 3 Mara…") instead of thanking the author for excerpts
- chore(deps): **libraries upgraded** — Microsoft.Extensions.AI 11.0.1, OpenAI 2.15.0, OllamaSharp 5.5.2, ModelContextProtocol.AspNetCore 2.4.0, SkiaSharp 4.158.0, test SDK 18 / xunit runner 3; React 19.3, React Router 7.18, axios 1.21, Vite 8.4, vite-plugin-pwa 2, ESLint 10, typescript-eslint 8.74. The Docker image builds the UI on Node 24 (Node 20 is out of support). Unused `zustand` and the obsolete `@types/react-router-dom` are gone. EF Core / ASP.NET stay on 10 (LTS) — 11 needs .NET 11
- chore(ui): **lint is clean** — effects that set state right away now derive it instead (library and public book loading, the profile name, the book chat's pending messages), notification permission follows the browser's changes, and the Vite config no longer uses `__dirname`
- perf(ui): **pages load when first opened** and the libraries sit in chunks of their own (React, Markdown, the rest), so the first download is about a fifth of what it was and a release only re-downloads the app's own code

## v0.5.9 — 2026-11-29

- feat(telegram): **lock the Story Bible and write chapters from the book's topic** — `/lock` and a 🔒 button on the status card; `/write` (the next unwritten chapter), `/write N [instructions]` (writes Chapter N, or rewrites it from its outline) and a ✍️ Write Chapter N button on the status card. Before, a Write card only came after an outline was added or changed in the chat. Writes go through the book chat (a Write suggestion applied at once), with its usual check and follow-ups
- feat(telegram): **Participate can lock the bible and write / rewrite** — on the book, chapter and section cards too; in Interactive books the chapter card's ✍️ Write and the section card's ✍️ Write section now write through the book chat (Write section was hidden for them). Moving, breaking down, checking, archiving and settings stay Control
- feat(telegram): **➕ Insert before / after** on chapter cards (Participate) — a new chapter right next to it, inside its section when that has several chapters, otherwise as a section of its own
- fix(book chat): **moves and inserts of one reply keep the order the chat proposed** — its chapter numbers all mean the book before the reply (now said in the prompt), the batch runs in reply order, and applying one move or insert alone also applies the open ones listed before it, so applying them one by one in another order can no longer put chapters elsewhere
- fix(book chat): its tip to lock the Story Bible now names where to do it (the web button, or `/lock` / 🔒 in Telegram)
- fix(ui): **tapping a switch (e.g. Illustrate this book, Let the book chat read parts of the book) no longer turns the screen black on phones** — the switch's hidden checkbox was positioned against the whole app layout, and focusing it scrolled the layout off screen. The switch now holds its checkbox, and the app layout can no longer be scrolled by focus at all
- feat: **one ✍️ Write / Rewrite per chapter and one ✍️ Write section, everywhere** — on every chapter of the Chapters page and on the chapter page, Telegram cards and `/write` (now for Autonomous books too), MCP `write_chapter` / `write_section`. The same button and endpoint (`agent/write`, `agent/write-section`) for both modes; the server picks what it does: Interactive books write in the book chat, Autonomous books run Write Book's cycle for that chapter (pre-check → write → check → fixes). The Chapters page's separate **▶ Write** / **▶ Write section** are gone, and a one-chapter section is written from its chapter's button
- change: **an Autonomous chapter's Write now runs the whole cycle** (pre-check, write, check, fixes, Done) instead of the Writer alone — the same as ▶ Write did and as Write Book does; 🖋 Edit prose and 🔍 Check stay separate
- feat: **writing a chapter with unwritten chapters before it asks first** — a confirmation in the web UI (chapter and section writes, both modes), ✍️ Write anyway on Telegram cards, and for `/write N` a reply with *Write Chapter N anyway* / *Write Chapter M instead*

## v0.5.8 — 2026-11-04

- fix: **long LLM calls no longer stop at 100 seconds on the OpenAI and Google AI Studio providers** — they ignored the configured timeout and used the OpenAI SDK's built-in 100 s, so a long chapter write or continuity pass could be cut off mid-stream and fail the run. They now use the preset's timeout, or 300 s when none is set (as OpenAI-compatible does)
- feat: **Google AI Studio uses Gemini's own API** instead of its OpenAI-compatible layer. Gemini's thinking is now saved as 💭 Thinking messages; **Reasoning Effort** sets its thinking budget (it was accepted in the UI and silently dropped before; Disabled turns thinking off where the model allows); a reply Gemini blocks or stops (safety, recitation…) now fails with that reason instead of ending empty; and API errors show Google's own message. Existing settings keep working — an endpoint ending in `/openai` is read as the base API. Embeddings are unchanged. When Gemini is busy ("high demand", rate limits — common on the free tier) the request is tried again up to 3 times, waiting 2/4/8 s or as long as Google asks. Tested against the live API (gemini-3.5-flash: thinking, Reasoning Effort off, the book chat's JSON schema, embeddings)
- fix: a server whose `LlmDefaults__Provider` is not Ollama no longer gives new users Ollama's `localhost:11434` as the endpoint when `LlmDefaults__Endpoint` is unset — the provider's own address is used

## v0.5.7 — 2026-11-04

- feat(telegram): **suggestion details open in place** — tapping *details* no longer posts a new message: the suggestions message itself shows that suggestion in full, with its Apply / Reject (or Undo) buttons, **‹ / ›** to page through the others and **☰ All changes** to go back to the list
- fix(book chat): **fewer suggestions "left out"** — the chat now accepts more of the ways models write a change (a section's plan in its text instead of its fields, other spellings of the field list, "4 chapters" or "3-4" as a chapter count), and when something still can't be proposed it asks the model once to fix it before replying. What's still left out says why more clearly (e.g. `"chapters" … (it was "8") — a part of the story that needs more chapters is split into several sections`, or `"changes" was empty`)

## v0.5.6 — 2026-10-26

- feat(book chat): **the book chat works in sections** — it now sees the book's sections, each with its chapters listed under it, its plan and how many chapters it is planned for (chapters keep their book-wide numbers; sections are "Section N"). New suggestions: **New section** (a new part of the story — one chapter holding its plan, with how many chapters it will need; at the end or after Section N), **Section plan** (change a section's plan or chapter count), **Move section** and **Remove section** (only sections with nothing written), **Write section** (writes every unwritten chapter of a section, one at a time, each checked before the next starts) and **Breakdown** (▶ Run: the planner divides a section into chapters and they come back as suggestions — apply them together; the section keeps its overall plan). **New chapter** can go at the end of a given section. A new section planned for several chapters is offered its breakdown, and a broken-down section a **Write section** card. All of them can be undone, except Write section (undo each chapter's writing) and Breakdown (it changes nothing itself). With **Let the book chat read parts of the book** on, the chat can also ask for a section's full plan. Telegram shows the new suggestions too

## v0.5.5 — 2026-10-26

- feat(book chat): **the chat can read the parts of the book it needs** — off by default; turn on **Let the book chat read parts of the book** in Book Settings, or ask the chat to turn it on and apply its **Setting** card. When a request needs more than the summaries the chat sees ("in chapter 3, change what Mara says at the gate"), the LLM first asks for up to 6 parts in full — chapter text, chapter plans, character cards, plot threads — the chat shows "📖 Reading Chapter 3, Mara before replying…", the app sends them back, and the answer to that is the reply. A second LLM call happens only when it asks for something. Also `chatPartRequestsEnabled` in MCP `update_book`. Migration `ChatPartRequests`
- feat(clarifications): **clarifications have versions** like characters and plot threads — every change of a question or answer is kept, whoever made it (web, Telegram, MCP, the planner, the book chat, a rewind); 📜 on the Clarifications page lists them and restores one. Your own edits in a row update one version. MCP `list_clarification_versions`, `restore_clarification_version`. Migration `AddClarificationVersions` (existing clarifications start at version 1)
- feat(book chat): **notes no longer pile up** — the chat sees your notes numbered (N1, N2 …) and, when a decision changes, proposes **Update note** for the one on that subject (or **Remove note**) instead of adding a second, contradicting note. Both can be undone

## v0.5.4 — 2026-10-25

- feat(telegram): **no more topics in the private chat** — the bot never opens topics itself. Tapping a book in `/books` (or creating one with `/newbook`) shows its card right there and **doesn't follow it anywhere**. Following is explicit: the book card's **🔗 Chats** lists the chats that follow the book (each with *disconnect*) and makes a one-time code for the access you pick — the same code as Book Settings → Telegram, with a link for this private chat, a link to add the bot to a group, and `/bind CODE` for a topic or channel. Turn topic mode off in @BotFather if it's on: with it, Telegram starts a new topic for every message you send outside one
- feat(telegram): **`/book` works in every chat that follows a book** — for the owner, and for everyone with **Participate** access there: they can view everything, edit the Story Bible, characters, plot threads and chapter outlines, answer clarifications and download; the book's settings, archiving, restoring versions and writing/checking chapters need **Control**, and only the owner changes the LLM preset or connects chats. Access is checked again on every tap. Replies to a card work in groups too
- feat(telegram): the book card has **⬇️ EPUB / FB2 / HTML / 🗂 Metadata** download buttons

- fix(telegram): a suggestion's **changes** no longer sit in a code block that scrolls sideways on a phone — each changed line wraps, added lines marked 🟢, removed ones 🔴 and struck through
- fix: **every edit of the book's content is a version** — editing a chapter's outline in a Telegram card or through the book chat now saves a chapter version (before it changed the chapter in place, so its version list didn't show it), and the Story Bible and book details keep the state you saved, not only the one before. To keep the lists short, an edit by you (web UI or Telegram) on top of your own last version **updates that version**; anything else in between (an agent, the book chat, a restore) starts a new one. The change log behind Rewind still keeps every save. An outline-only edit keeps the chapter's embeddings and summary instead of making them again
- feat(chapters): **insert, move and split chapters** — **＋ After** / **＋ Insert at the start** add a chapter anywhere, **↑ / ↓** move chapters, and **✂ Split** divides a chapter's outline between it and a new chapter right after it; both go back to Outlined to be written again (the old text stays in the first chapter's versions). Chapter numbers now follow the order (a chapter's place is stored separately from its number), and plot threads' and characters' chapter numbers move along. **Archived chapters keep their place**: *Show archived in place* lists them between their neighbours ("archived · was Ch. N"), and restoring puts them back there. Existing books: number gaps left by archived chapters are closed. Also over MCP (`create_chapter` with `afterChapterId`/`atStart`, `move_chapter`, `split_chapter`). Migration `AddChapterSortOrder`
- feat(chapters): **sections** — the plan is made of sections, each spanning one or more chapters (one by default). Every existing chapter became a section of its own, so books look the same until you use them. **＋ Chapter here** adds a chapter to a section and **✂ Split** now keeps both halves in one section; a section with several chapters shows as a box with its own overall plan (**✎ Plan**), moves, archives and comes back as a whole, and its chapters move within it or into the neighbouring section. A section with one chapter simply has that chapter's plan. Plot threads' "introduced/resolved in" and characters' "first appearance" count sections. The sidebar labels chapters "3" / "3.2" (section.chapter). New Book Settings switch **Show sections in the book**: downloads (HTML, EPUB, FB2) and the reader give each section a part heading ("I. Title"). Rewind covers sections. MCP: `list_sections`, `update_section`, `move_section`, `move_chapter_to_section`, `archive_section`, `restore_section`, and `create_chapter` takes `sameSection`/`sectionId`. Migration `AddSections`
- feat(planning): **planning works in sections** — Plan Book outlines sections (the target count is now a number of sections) and marks the ones that need more than one chapter. **⋔ Break down** (Chapters page, MCP `break_down_section`) has the planner divide an unwritten section into chapters — into a number you give, or as many as it needs (2–4); the section keeps its overall plan. Autonomous runs break down the marked sections on their own before writing them. The Writer gets a chapter's section plan and its sibling chapters, so each tells only its share. Migration `AddSectionPlannedChapters`
- feat(book chat): the co-author can **insert, move and remove chapters not written yet** anywhere in the book ("add a chapter between 3 and 4 where…") — new suggestion **Move chapter**; written chapters stay where they are, and of them only the last can be removed. Every such change can be undone. Telegram chapter cards get **⬆️ Move up / ⬇️ Move down**
- feat(telegram): **🧩 Sections** on the book card — a list of the sections and a card for each: edit its plan (for a one-chapter section that is the chapter's plan), see its chapters, **➕ Chapter in this section**, and with Control **⬆️/⬇️** move it, **⋔ Break down** an unwritten section into chapters (let the planner decide, or 2 / 3), **🗄 Archive** / **♻️ Bring back** it with its chapters. Chapter cards show their section ("part 2 of 3"). The target count and the plot-thread / character numbers are labelled as sections
- feat(export): the **metadata** download starts with what each section holds **now** — Story Bible, clarifications (open first, archived folded), characters, plot threads (archived folded) and chapters (plan, status, words, summary) — with links to each section, and only then the full timeline
- feat(runs): **write or check one section** (Autonomous books) — **▶ Write section** on the Chapters page writes a section's unfinished chapters the way Write Book does (broken down first when the planner expects several chapters, then pre-check → write → check → fixes for each), and **🔍 Check** checks each of its written chapters; a one-chapter section shows them on its chapter card. The chapter page gets back its own runs: **✍️ Write / Rewrite**, **🖋 Edit prose** and **🔍 Check** for that chapter. REST `POST agent/write-section/{sectionId}`, `POST agent/continuity?chapterId=|sectionId=`; MCP `write_section`, `run_continuity_check(sectionId)`; Telegram section cards **✍️ Write section** / **🔍 Check section** (Control)
- feat(telegram): **`/plan`** and a **🗂 Plan only** button on an unplanned book's status card — plan the book (Story Bible, characters, plot threads, sections) and stop so the plan can be reviewed before writing. Interactive books get **🔒 Lock bible & start writing** on the book card
- feat(mcp): what the web UI could do and MCP couldn't — `archive_chapter` / `restore_chapter`, chapter versions (`list_chapter_versions`, `get_chapter_version`, `activate_chapter_version`), archiving and versions of characters and plot threads (`archive_*`, `restore_*`, `list_*_versions`, `restore_*_version`), Story Bible snapshots (`list_story_bible_versions`, `restore_story_bible_version`), planning phases (`complete_planning_phase`, `reopen_planning_phase`, `clear_planning_phase`), `retry_book_chat_message` and `export_book` (html / fb2 / epub / metadata, or one chapter). `set_llm_config` lists `OpenAICompatible`. The README lists every MCP tool
- fix: checking a chapter that isn't written yet is refused with a clear message instead of quietly reviewing the whole manuscript; after a server restart the note names the buttons that pick up (Plan Book / Write Book, `/plan` / `/continue`) instead of a "Continue" button the web UI doesn't have

## v0.5.3 — 2026-10-25

- feat(book chat): **Anything else?** under every set of suggestions — write what else to change and tap **↻ Revise suggestions**: the co-author gets those suggestions in full together with your note and answers with a complete corrected list (keeping what was right, fixing the rest, adding what you asked), which replaces the open ones. In Telegram, reply to the suggestions (or their reply) with your note. MCP: `revise_book_chat_suggestions`. Migration `AddChatRevision`
- fix(book chat): **new messages show up without reloading** — a rejoin of the live connection that hung on a half-dead connection (mobile, proxies) blocked every later heartbeat, so nothing arrived until a page refresh; joins now time out and restart the connection, a lost restart is picked up by the heartbeat, and the chat is re-read every 15 s while the live connection is down (every minute while it is up, and at once when the tab is shown again). The studio header shows **⚠ Reconnecting…** while live updates are down
- fix(book chat): "Could not load the chat: Network Error" no longer sticks — a failed load is retried (5 s, doubling up to a minute, and at once when the device is back online or the tab is shown again) and the message goes away as soon as a load succeeds. After a reconnect that could not replay the missed events (e.g. a server restart) the chat is re-read too
- feat(book chat): **several chapter writes in one batch run one full cycle at a time** — the first chapter is written and checked; the next waits (status **Queued**) until every follow-up suggestion of that chapter (fixes, new characters, thread updates) is applied or rejected, then starts on its own, so each chapter builds on the reviewed one before it. Queued writes can be started early (**Start now**) or cancelled, on the web and in Telegram. Migration `AddProposalQueue`
- fix(telegram): a suggestion's **details** now show what the web UI's card shows — its kind and status, the instructions for Write/Revise, the change as the same line diff (+/− lines, unchanged stretches folded), the result, and an **Open ↗** link once applied. Before, write/revise suggestions showed nothing and other changes only loose field blocks

## v0.5.2 — 2026-10-24

### Telegram: your account and your books
- feat: **link your Telegram account** — Settings → Telegram → **Link Telegram account**, then open the one-time link (or send the `/start acc_…` command to the bot). One Telegram account per abook user; **Unlink** in Settings or `/unlink`
- feat: **create books in Telegram** — `/newbook` in the private chat with the bot is a wizard card: reply with the title and premise, pick genre, language, mode and chapter count with buttons (or type them), tap ✏️ to change anything, then **✅ Create**. The book gets its own topic and its book card. It needs your default LLM preset
- feat: **manage your books in the private chat** — `/books` lists them (tap one to open it in its own topic), `/book` in a book's topic opens its card: title, premise, genre, language, target chapters, mode, illustrations, the LLM preset, and the Story Bible, characters, plot threads, chapters and clarifications. Each is one message edited in place: ✏️ a field, **reply to the card** with the new text, then **💾 Save** (it warns if something changed meanwhile). Characters, threads and chapters can be added, archived and brought back; every part has **🕘 Versions** with restore; chapters show their outline (editable), **📄 File**, **✍️ Write** and **🔍 Check**. Book management is only in the private chat, for the owner
- feat: the owner, through the linked account, has **full rights on their books** in any connected chat
- feat: **suggestion details** — every suggestion line ends with a **details** link; tapping it posts what exactly the suggestion changes (field by field, was → now, the conflict it answers) with its own Apply / Reject
- feat: **rich messages** (Bot API 10.1) for the suggestions, their details, the cards, the status card, the rewind preview and `/help`: headings, tables, collapsible sections, links inside the text (each card field has its own *edit* link; list items are links), long fields shown in full, and times in the reader's own time zone. When a Bot API server doesn't support rich messages, the bot sends the same content as plain messages with the links as buttons

## v0.5.1 — 2026-10-24

- feat: **Telegram: pick several suggestions** — tick boxes on each suggestion, then **Apply ticked** / **Reject ticked** (one batch, like Apply selected on the web); **Apply all** / **Reject all** when nothing is ticked; one **Choose option A/B** button per alternative; ↻ Run again for steps. Or reply to the suggestions with their numbers: `1 3`, `apply 1, 3`, `reject 2`
- fix: the Telegram settings card (code, links, `/bind` command) and the prompt placeholders were white on white in the dark theme; each value now has **Copy** (works on plain-HTTP installs too) and links an **Open** button
- fix: the MCP setup instructions show this server's real address instead of `localhost:5000`, have **Copy** buttons, and put your API token into the copied config while it is shown
- fix: **Telegram: suggestions can be applied from chats with Participate access** (the default). Applying, rejecting and undoing book-chat suggestions was limited to Control, so in a newly connected chat the suggestions arrived with no buttons at all. Applying is part of using the book chat, so it now comes with Participate; Control keeps starting/stopping runs, `/rewind` and `/unbind`. Suggestion messages already in a chat get their buttons on the next sync; in a Read-only chat they say why there are none

## v0.5.0 — 2026-10-24

### Rewind
- feat: **rewind the whole book and its chat to an earlier moment** (book sidebar → ⏪ Rewind): pick a moment — before one of your chat messages, after a reply, after a chapter version, before/after a run — check the preview, confirm. Every part gets the state it had then **as a new version** (chapters, Story Bible, characters, plot threads, clarifications, title/premise/planning progress, book-chat suggestions), so everything in between stays in each part's history; parts made since are archived, parts deleted since come back. Settings and illustrations are not rewound
- feat: book-chat messages after the moment are **hidden** — collapsed in the chat, never sent to the LLM again — and the chat's memory goes back to what it was then. There is no fast-forward
- feat: rewind from **Telegram** — reply `/rewind` to a message (or pick a moment from buttons), confirm the preview; every connected thread gets a divider, rewound replies are crossed out, changed chapters come as new file versions. Control only, chat admins in groups. And over MCP: `list_rewind_points`, `preview_rewind`, `rewind_book`
- feat: a **change log** of every change to the book's content (whatever makes it) is what the rewind works from; it starts when this version first runs, so books can be rewound to any moment from then on

### Telegram bot
- feat: **follow and steer a book from Telegram.** One bot per server (`TELEGRAM_BOT_TOKEN`; `ABOOK_HOSTNAME` for a webhook, otherwise long polling). Connect a book from Book Settings → **Telegram** with a one-time code: a private chat (each book its own topic when topic mode is on in BotFather), a group, a forum topic (`/bind CODE`) or a channel
- feat: **access is the chat** — everyone who can post in a connected chat or topic gets the access chosen for it: **Read** (status, notices, files), **Participate** (default: also answer the planner's questions, `/export`, `/note`, the book chat) or **Control** (also start, continue and stop runs and apply book-chat changes; can be limited to the chat's admins). No abook accounts on the Telegram side; disconnect from Book Settings, with `/unbind`, or by removing the bot
- feat: a pinned **status card** edited live (step, chapters done, words written so far, tokens of the run) with Stop / Start / Continue, Refresh and Export buttons
- feat: the planner's **questions one at a time** — reply to the question message to answer, or Skip; plain messages never count as answers
- feat: **a file after each chapter edit** (EPUB, FB2 or HTML per chat), sent as a reply to the chapter's previous version (v2, v3…); manual edits are sent once they settle. Also the planning document when planning completes, the **whole book** when the last chapter is done, rendered **illustrations** as photos, and `/export` on demand
- feat: **live drafts** in private chats — the chapter as it is being written, with a stop button that stops the run (Control)
- feat: **Interactive books in Telegram** — write in the chat to talk to the book chat; replies arrive with their suggested changes as ✅ / ✖️ / ↩️ buttons (Apply all, Retry, confirm when something changed since)
- feat: answers, notes and chat messages sent from Telegram show **who sent them** (✈️ Telegram · @name · chat) in Agent Messages, Clarifications and the book chat; starting, stopping and connecting add a note to the book's messages
- feat: single-chapter export (`BookExportService.ExportChapterAsync`)
- feat: `TELEGRAM_API_URL` — use a self-hosted Bot API server (files up to 2 GB instead of 50 MB)
- feat: chapters edited by hand in the web UI or over MCP (and restored versions) reach the bot too

## v0.4.3 — 2026-10-23

- docs: README, AGENTS.md and CLAUDE.md checked against the code — Semantic Kernel is gone (direct provider clients), the OpenAICompatible provider is listed, the MCP tool count is 53, the workflow buttons are Plan Book / Write Book / Illustrate Book, and the book sub-pages list matches the routes (no `StatePage`)
- chore: removed the unused Semantic Kernel package (Core now references `Microsoft.Extensions.AI.Abstractions`, Infrastructure `Microsoft.Extensions.AI.OpenAI`) and the unused `handleContinue` / `continuePlanning` / `continueWorkflow` UI code
- feat: **re-run a step from the book chat** — ask the chat to check a chapter's outline, re-run the continuity check of a written chapter, or summarize a chapter again, and it offers a card (`check_outline`, `check_chapter`, `summarize_chapter`) with **▶ Run** / **↻ Run again**. The step changes nothing itself; its findings come back as proposals — a corrected outline, patches or a revision, new characters and plot-thread changes. Steps run after the other changes applied with them, and are skipped when the same apply already re-checked that chapter
- feat: **tick the book-chat suggestions you want** — when a reply has several cards, each has a checkbox; **Apply selected** / **Reject selected** act on the ticked ones (**Apply all** / **Reject all** when none are ticked). Alternatives (option A/B) are still chosen as a whole
- feat: **fixes to one chapter applied together are one edit** — several passage fixes of the same chapter, applied with Apply selected or Apply all, make a single chapter version instead of one per fix; undoing any of them undoes that edit (the others are marked undone too). A fix whose text is gone fails on its own without stopping the rest
- fix: patches that overlap each other are no longer applied on top of one another (which could garble the text) — the overlapping one is skipped

## v0.4.2 — 2026-10-23

- feat: **no live update is lost on a flaky connection** — every live event of a book carries a sequence number and a server session id, so the page knows exactly what it missed while disconnected and gets those events replayed when it rejoins (streamed text included) instead of re-reading everything; only after a server restart or a gap of more than 5,000 events / 10 minutes does it fall back to a full re-read. A **heartbeat** every 15 seconds (and when the tab or network comes back) restarts a connection that stopped answering and catches up on any event that went missing

## v0.4.1 — 2026-10-23

- fix: **Autonomous is the default mode** again when creating a book (and listed first)
- fix: **a new Interactive book waits for Start** — creating it (UI, REST or MCP) no longer starts the chat, so the premise and LLM preset can be checked first; the chat page links to both and has a **Start the book chat** button (MCP: `start_book_chat`)
- fix: **the book chat no longer flickers** — a sent message appears at once, and the streamed reply stays on screen (with "Preparing changes…" while the LLM writes the proposals) until the saved reply with its cards replaces it in place
- feat: **the book chat opens instantly** — the newest page of each book's chat (up to 50 messages) is kept in browser storage and shown right away, then replaced by the server's copy; earlier messages still load with "Load earlier messages". The stored chats are removed on sign-out
- feat: **next steps without asking** — applying a chapter's outline (a new chapter or an outline change) posts a **Write Chapter N** card at once, without an LLM call; for a chapter already written, a card to revise it to the new outline. Not offered when such a card is already open or the same apply wrote the chapter
- fix: **mobile: the page no longer scrolls as a whole** — the layout fits the visible screen (browser toolbars and the on-screen keyboard included) instead of `100vh`, so the header no longer slides away leaving an empty band below the UI
- fix: diffs of something new (a character, a fact) no longer show a red empty line removed; blank lines and empty fields are left out of the diff

## v0.4.0 — 2026-10-22

### ⚠️ Interactive books replace human-assisted mode
- ⚠️ **breaking: human-assisted mode is gone.** A book is now **Autonomous** (the planning pipeline and workflow, unchanged — minus the review pauses) or **Interactive**. Books that were human-assisted become Interactive; those that already have prose start with their premise and Story Bible locked. The section chat, its review pauses (after each planning phase, before each chapter and before each rewrite) and their REST/MCP endpoints are removed
- feat: **Interactive books are written in a chat.** Tell the LLM what you want — a character, a plot thread, a chapter, a change — in any order. It replies, flags **conflicts** with what the book already establishes, and proposes changes as cards (with a diff) that do nothing until you **Apply** them; Reject, Apply all, and **Undo** (restores what the change replaced; a later change to the same thing must be undone first). For a conflict it offers alternatives (option A: adapt the request, option B: change the book) — choosing one rejects the other
- feat: **no chapter count, no up-front outline** — chapters are added one at a time, always at the end (only the last chapter can be removed). `write_chapter` runs the Writer; afterwards the chapter is summarized and checked, and the follow-ups are posted as proposals: patches and a revision for the checker's issues, plus the characters and plot-thread changes the chapter introduced
- feat: **foundation and writing stages** — a new Interactive book opens with the LLM proposing a Story Bible from the premise and asking questions. The premise and Story Bible can be discussed until you press **Lock bible & start writing** (or apply the first chapter write); from then on they are fixed canon — the chat flags requests that contradict them instead of changing them, and the Story Bible page is read-only. Only you can unlock them, in Book Settings
- feat: **the chat stays cheap however long it gets** — each request sends a size-capped digest of the book (premise and notes, Story Bible, one line per character and thread, and what each chapter tells), a rolling summary of older messages, and only the last 6 messages, each cut to 1,500 characters; past replies are resent as their text plus what became of their proposals
- feat: **mobile-friendly** — the chat is a single column with proposal cards under each reply and the input pinned to the bottom. On phones the sidebar now starts collapsed (when you have not chosen yet) and, when expanded, overlays the page instead of squeezing it
- fix: a second edit of the same character or plot thread from a chat no longer fails on a duplicate version number (the old section chat had the same problem)
- REST: `api/books/{id}/book-chat` (`GET`, `POST`, `retry/{messageId}`, `kickoff`, `proposals/apply` (`{ ids, force }`, 409 with the stale ones), `proposals/reject`, `proposals/{id}/undo`, `lock-bible`, `unlock-bible`); `mode` on book create/update (target chapters optional for Interactive). Planning and workflow endpoints return 409 for Interactive books; editing a locked Story Bible or premise returns 409. SignalR `BookChatUpdated(bookId, messageId)` replaces `SectionChatUpdated`
- MCP: `get_book_chat`, `send_book_chat_message`, `start_book_chat`, `apply_book_chat_proposals`, `reject_book_chat_proposals`, `undo_book_chat_proposal`, `lock_story_bible` (they wait for the work to finish); `create_book` / `update_book` take `mode`. There is deliberately no MCP unlock

### Groundwork for Interactive books
- feat: **chapter summaries** — a new summarizer records what a written chapter actually tells (a short account plus the facts it establishes, with characters and plot-thread changes it introduced). Where a chapter has one, prompts use it for the "story so far" instead of the chapter's outline, which written prose may have drifted from. Token stats list the calls as `ChapterSummarizer`
- change: a book with target chapter count 0 is open-ended — prompts say "open-ended" and the Writer is no longer told "chapter N of 0"
- internal: `EditorAgent.PatchAsync` applies approved verbatim patches without changing the chapter's status and reports which applied

## v0.3.1 — 2026-10-19

### Human-assisted mode
- feat: **chat with the LLM about the section you are reviewing.** When a human-assisted run pauses — after the Story Bible, Characters, Plot Threads and Chapter Outlines, and before each chapter's creative rewrite — the section's page opens with a chat panel beside it. Ask questions or say what to change; the LLM sees the section as it was when the chat began, the whole conversation, and its current version, and answers or rewrites the section, which is saved straight away (with history: snapshots, versions and archived — not deleted — characters and threads) and shows on the page. Press **Complete** to continue the run. Replies stream live, Stop also stops a reply, and Complete waits until a reply has finished. Token stats list the calls as `SectionChat`
- feat: **a review pause before each chapter is written** — after the pre-write check, the chapter's page opens with the chat on its outline, so you can add details (or edit the outline yourself) before the Writer starts
- feat: **keep the decisions of a chat** — Complete asks the LLM for a short note of the decisions and preferences from the discussion; edit it and save it as a clarification (editable on the Clarifications page, read by every later prompt), or complete without one
- feat: **see and undo the chat's changes** — every reply that changed the section has **Show changes** (a line diff), and the latest change has **Undo**; undoing is itself a change, so it can be redone. Characters and plot threads that come back get their archived card back, portrait included
- MCP: `get_section_chat`, `send_section_chat_message` (waits for the reply), `undo_section_chat_change`, `summarize_section_chat`, `complete_section_review` (optional note and rewrite instructions)
- change: the "Want anything to add?" question after each planning phase is gone — the pause is now a review step (edit, chat, Complete), and nothing is saved as a clarification any more. Notes saved by earlier versions are kept. The pause before a chapter's rewrite still takes optional rewrite instructions on the Agent Messages page
- fix: edits made during a planning pause now reach the next phase — before, the next phase worked from the copy made before the pause
- REST: `GET/POST /api/books/{bookId}/section-chat/{questionMessageId}`, plus `/undo`, `/summary` and `/complete` (`{ note, answer }`); SignalR `SectionChatUpdated(bookId, questionMessageId, busy)`. `POST messages/answer` (and MCP `answer_agent_question`) return 409 while a chat reply is in progress

## v0.3.0 — 2026-10-01

### ⚠️ Breaking changes
- ⚠️ **breaking: sign-in moved from cookie sessions to JWT — everyone has to sign in once after updating.** The browser now holds a short-lived access token in memory and renews it with a rotating, revocable refresh token in an httpOnly cookie that is only sent to `/api/auth`; signing out (or an admin changing your password) ends the session for real. Books, presets and MCP API tokens are unaffected; the login page explains the one-time sign-in
  - New env vars: `Jwt__SigningKey` (32+ random characters), `Jwt__AccessTokenMinutes` (15), `Jwt__RefreshTokenDays` (30). **Nothing has to be added to update:** without `Jwt__SigningKey` ABook generates a key, stores it in the database and keeps using it, logging a ⚠️ warning at each startup and showing admins a banner. Move it into your configuration with `docker compose exec abook-api dotnet ABook.Api.dll secrets show`
  - REST clients: send `Authorization: Bearer <accessToken>` from `POST /api/auth/login` (or `/api/auth/refresh`); `/mcp` accepts that token or the MCP API token, no longer the session cookie
  - fix: the Docker image installs `libgssapi-krb5-2`, so the PostgreSQL driver no longer logs a `libgssapi_krb5.so.2` error on every start (and above the `secrets show` output)
- ⚠️ **breaking: no more global or per-user LLM configuration — every book has its own settings, and every user has a default preset.** A new book gets a copy of its owner's default preset (a sequel copies its base book); changing the preset or the default later never touches existing books. The update migrates automatically: each book that relied on the user or global configuration gets a copy of it, each user gets a private **Default** preset made from their old settings (or the global ones) as their default, and the old global/user rows are removed. `LlmDefaults__*` no longer configures anything at startup — it only seeds the "Default" preset of users created from now on
  - **Settings** now has a **Default LLM Preset** picker instead of the LLM form; edit a book's settings on its own Settings page, and manage presets (with **Make default**) on the Presets page
  - **Shared presets** (no owner) can be used by everyone, including as a default, but only admins can create, edit or delete them; admins share a preset with **Shared with everyone** (one-way). A user's private presets are now deleted with the user instead of turning shared
  - REST: `GET/PUT /api/configuration` require a `bookId` you own (before, any signed-in user could read any book's settings, API keys included). New `GET /api/presets/default` and `PUT /api/presets/{id}/default`
  - MCP: `get_llm_config` / `set_llm_config` act on your default preset, or on one book with `bookId` (a shared default is copied into a private "Default" preset rather than edited); `apply_preset` makes a preset your default, or copies it into one book with `bookId`; `list_presets` reports `isShared` / `isDefault`; `generate_book` refuses to start when you have no default preset
  - A book without settings (e.g. created while you had no default preset) stops with a message telling you to choose a preset on its Settings page

### Illustrations
- feat: consistent objects, clothes and places — the illustrator keeps a per-book registry of recurring visual assets (props, outfits, places, creatures, vehicles), registering each the first time an image shows it and repeating its description word for word in every later image; characters get a usual outfit and wear it unless the story dresses them differently, and each chapter is planned with the prompts of the images just before it so outfits and places carry over. Review and edit the registry on the Illustrations page or with MCP `list_visual_assets` / `update_visual_asset`; an edit updates every prompt that shows the asset. Use **Rewrite descriptions** once on existing books to split clothing out of the character descriptions
- feat: the base number of illustrations per chapter is a setting (**Illustrations per chapter** in the image settings and presets, default 2; MCP `imagesPerChapter`); the illustrator still plans more when a chapter genuinely needs them
- feat: downloaded books are much smaller — illustrations are re-encoded as JPEG (longest side up to 1600 px) in the HTML, EPUB, FB2 and metadata exports; the stored originals stay lossless
- feat: Unsloth Studio as an image provider — pick **Unsloth Studio** in the image settings, enter the Studio address and an `sk-unsloth-…` API key, and optionally an **Image model** that ABook loads when Studio has none loaded (Studio swaps out its text model by itself, so one Studio can serve both: use it as an **OpenAI Compatible** text provider at `…/v1`). Seeds, steps, CFG and negative prompts are all honoured, so character consistency works as with Z-Image. MCP `set_llm_config` gains `imageProvider`, `imageApiKey` and `imageModel`

### Exports
- feat: **Download Metadata** is now a chronological log of how the book was made — one timeline (grouped by day) of book and story-bible edits, generated and edited characters and plot threads, chapter outlines and versions (word counts and planning changes, never the prose), agent questions and answers, feedback, notes and folded reasoning, runs, workflow steps, every LLM call, and illustration plans and renders. An overview sums up LLM calls and tokens by agent and by model, and the 👁 button next to the font controls opens a list of categories to show or hide. The book text and the images shown in the book are left out; character portraits stay
- feat: the metadata export uses the full window width instead of a 980 px column
- feat: clarifications in the metadata export read as a dialogue — **Question** above the question, **Answer** above the answer — instead of a two-column table
- feat: the metadata timeline shows each clarification question as one entry — the question, then how you answered (or skipped) it and whether it was later edited or archived; questions imported from older chat rounds and notes after a planning phase replace their separate chat question and answer — and the overview lists the current clarifications. Any chat question answered from now on also appears as one entry with its answer (answers now record which question they answer; older ones are left as they were)

### Planning
- feat: **Clarifications page** — the planner's clarifying questions now appear together on the book's new Clarifications page (sidebar ❓) instead of one by one in Agent Messages; answer each in its own box or skip it, and submitting the last answer completes the clarification step and planning carries on. Answers are saved as you go, so nothing is lost if planning is stopped or the server restarts, and a completed round is not asked again (reopen it from the page to get fresh questions). Edit, add, archive or restore clarifications there at any time. Agent Messages keeps its answer box for the human-assisted pauses; a note you add after a planning phase is kept as a clarification too
- feat: clarifications are part of the premise wherever an agent uses it — all planning phases, the writer, editor, checker and illustrator prompts, custom system prompts using `{PREMISE}`, and the prior-book context of sequels — so decisions made in the round are never dropped, even if planning was interrupted. Existing answers from the chat are imported on upgrade. MCP gains `list_clarifications`, `add_clarification` and `update_clarification`

### Runs
- fix: refreshing the page (or losing the connection) during a run no longer loses track of it — the sidebar shows the step actually running (e.g. "Editing Ch. 3…" rather than the step the run started with), the latest progress message comes back, and the text streamed so far reappears on the Story Bible, Characters, Plot Threads, Chapters and chapter pages, with new text continuing from where it left off
- fix: the Chapters page no longer shows the **+ Add** button to viewers who can't edit the book

### Settings
- fix: loading the model list from an endpoint that rejects the API key no longer signs you out — the provider's 401 used to be passed through and mistaken for an expired session. Failures (wrong key, wrong URL, timeouts, replies that aren't a model list) no longer crash the request either, and the Presets and book Settings pages now show why the list couldn't be loaded

## v0.2.0 — 2026-09-30

### Illustrations
- feat: AI book illustrations with a self-hosted Z-Image server. With **Illustrate this book** on, the LLM plans each finished chapter's illustrations (what they show, the paragraph they follow, positive and negative prompts chosen for the genre) and the cover once the book is written; nothing is rendered until you press **Illustrate book**, which runs the image model alone so the LLM can be unloaded first (automatic for Ollama)
- feat: consistent characters — each character gets an LLM-written visual description, repeated word for word in every prompt that shows them, and a reference portrait whose seed is reused for the scenes centred on them; re-roll a portrait, then re-render that character's scenes
- feat: new Illustrations page, figures inline in the chapter view and public reader, portraits and editable visual descriptions on the Characters page; every plan is editable, and an edited image keeps showing until re-rendered
- feat: rendered illustrations and the cover are embedded in the HTML, EPUB and FB2 downloads; the metadata export shows portraits
- feat: image endpoint, visual style, steps, CFG, sizes and timeout are part of the LLM configuration and presets (with Test connection); MCP gains `list_illustrations`, `update_illustration`, `plan_illustrations` and `render_illustrations`
- feat: one style for the whole book — the illustrator writes an art direction once (style, a portrait composition shared by the whole cast, a book-wide negative prompt) that is added word for word to every image; editable on the Illustrations page
- feat: planned illustrations are saved one by one as the LLM streams them, so an interrupted planning run keeps what it already wrote
- change: the illustrator plans one or two images per chapter unless a chapter genuinely needs more
- change: illustrations never rely on negative prompts (Z-Image Turbo ignores them at CFG 1.0) — every request tells the LLM to make each image come out right from its prompt alone, and whether negatives take effect at the configured CFG
- change: the Illustrations page follows the workflow — a whole-book Plan → Render bar, then Art direction, Characters, Chapters and Cover, each with its plan and render buttons in the same place; the sidebar gains **Illustrate Book** next to Write Book and Plan Book

### Security
- fix: the agent endpoints (`/api/books/{id}/agent/*`) required no login and checked no ownership — anyone who could reach the server could start runs on any book (spending the owner's API credits), stop them, or read their stream. They now require sign-in and book ownership
- fix: the SignalR hub required no login and let any connection join any book's group, receiving its full streamed text. It now requires sign-in and `JoinBook` checks ownership
- fix: `GET /api/models` and `POST /api/ollama/pull` were anonymous (an open proxy to caller-supplied URLs, and unauthenticated multi-GB downloads). Both now require sign-in; the model-list API key moved from the URL (`?apiKey=`, which lands in access logs) to an `X-Api-Key` header
- fix: MCP `stop_workflow`, `answer_agent_question` and `get_agent_status` did not check book ownership

### Stability
- fix: double-clicking a start button (or a UI and an MCP client starting together) could launch the run, then mark the *running* run Failed, dispose its cancellation token (Stop stopped working) and let a third run start. Runs now start only through `AgentRunnerService.TryStart`, which claims the book, the concurrency slot and the cancellation token in one locked step
- fix: a server restart while an agent was waiting for an answer locked the book for good — the answer resolved nothing, every new run was refused as "already in progress", and the next restart repeated it. Such runs are now closed out like interrupted running ones: the question is resolved and a chat note says to use Continue
- fix: Stop now always frees a book — a status left active with no live run is forced to Cancelled
- fix: runs started over MCP had no cancellation token, so Stop did nothing for them
- fix: an LLM stream that stalled mid-response hung the run and its concurrency slot forever (`HttpClient.Timeout` only covers the response headers, and the OpenAI/Google clients ignore `TimeoutMs`). An idle timeout between chunks now fails the call (`TimeoutMs`, default 5 minutes)
- fix: a SignalR failure while reporting a run's outcome could mark finished work as Failed or skip the error message; terminal notifications are now best-effort
- fix: the stream buffer was read by the refresh-restore endpoint while the agent appended to it (a `StringBuilder` is not thread-safe); it is now locked. The Editor's stop-at-notes check scans only the last lines instead of the whole chapter on every chunk
- fix: the Ollama and OpenAI-compatible clients created a new connection pool per call; they now share one
- feat: anonymous `GET /health` reports database connectivity

### Streaming & chat
- fix: reasoning models' inline `<think>` text was streamed into the chapter / planning previews (and could put phantom items in the live planning preview); thinking is now never streamed. Thinking — inline or from the provider's reasoning channel — is saved as one "💭 Thinking" chat message when each call ends, now also when it fails, times out or is stopped
- fix: question-gathering output was streamed into the chapter-outline preview; question gathering and the Continuity Checker no longer stream (only book content does)
- fix: after any network blip the UI silently stopped receiving live updates until a page refresh (a SignalR reconnect loses group membership). It now rejoins, retries the initial connection, and re-reads messages, chapters, token stats and run status
- fix: answering a question on one device left the question box open on every other tab/device; answers now broadcast and the other tabs clear it. Out-of-order message refreshes can no longer overwrite newer messages
- fix: the planner's question overview stayed in the chat forever as an unanswered question; it is now an informational note
- fix: a failed answer submission was silently swallowed; it is now shown with the text kept for retry. **Skip** sent whatever had been typed instead of an empty answer
- fix: "Continuity Checker" chat notes and prompts contained garbled characters (`â€”`, `â„¹ï¸`) from a double-encoded source file

### UI
- fix: "+ Add" on the Chapters page did nothing — the add-chapter form was lost in the header redesign; restored. The chapter "↺ Clear" button, dropped in the same redesign, is back
- feat: a render error on one page shows a message instead of blanking the whole app; an expired session now signs you out instead of every request failing silently
- fix: the public reader no longer tries to show planning notes (POV/foreshadowing/payoff) the public API never returns
- fix: all 22 existing TypeScript errors; CI now type-checks the UI (the Docker build does not)

### Prompts
- refactor: every LLM-facing string now lives in `AgentPrompts.cs` — `DefaultPrompts`, new `PromptTemplates` (fixed system prompts, all user-message templates and context blocks) and `RagQueries`. The prompt text itself is unchanged. The repository returns ancestor data instead of formatting it into prompt text; the Writer/Editor RAG retrieval was de-duplicated into `AgentBase.GetChapterRagAsync`
- fix: "Load Defaults" in Book Settings filled in a stale, hand-written copy of the prompts (its checker prompt asked for a JSON shape the parser doesn't read, breaking checks for books that used it). It now returns the real default templates
- fix: MCP `run_continuity_check` ignored its `chapterId`
- refactor: removed the unused `EditorSurgical` prompt; run states are `RunStates` constants instead of string literals

## v0.1.23 — 2026-08-25

- fix: planning agents no longer abort the whole run when an OpenAI-compatible endpoint (LM Studio, Ollama, vLLM) ignores the JSON schema types. Chapter numbers returned as `1.0`, `"3"` or `"Chapter 4"` are coerced instead of throwing `System.FormatException`, and text fields returned as arrays or numbers are flattened instead of throwing. Shared `LenientJson` reader used by `StoryBibleAgent`, `CharactersAgent`, `PlotThreadsAgent` and `PlannerAgent`
- feat: planning failures are self-describing — the chat message names the agent and quotes what the model actually returned instead of showing a bare `System.FormatException`. New `PlanningParse` helper wraps every `JsonDocument.Parse` in the planning agents, so "no JSON", "invalid JSON" and "root was not an object" all arrive with a 300-character snippet of the response
- feat: a single malformed entry no longer aborts a planning run — each array element is parsed on its own, unusable ones are dropped with a reason (index, cause, and the offending JSON), and the run continues. On success the agent posts a `⚠️` note listing what it dropped; when nothing survives, the error lists why each entry was rejected
- feat: `AgentBase.ReportNoteAsync` posts a non-fatal `⚠️` SystemNote — used for drops that did not fail the run, so they no longer have to masquerade as errors
- fix: keep-partial and Story Bible failure notes append the underlying `Reason:` instead of replacing it with generic advice ("Try again or simplify the premise")

## v0.1.22 — 2026-08-06

- feat: in human-assisted mode the per-chapter pause moved to where it is useful — after the Editor applies the mechanical patches, before the creative rewrite. The author now reads already-corrected prose instead of guessing what the Checker will find
- feat: the creative rewrite pass only runs when the Checker raised `rewrite` issues or the author typed instructions during the pause — a clean chapter no longer costs a full-chapter LLM call
- feat: author instructions from the pause are passed to the rewrite as a highest-priority block, and the rewrite re-reads the chapter from the DB, so edits made while the run was paused are the text being rewritten
- feat: nothing is locked while an agent waits for an answer — the Overview, Chapters and Chapter views keep their edit, clear and archive controls, and both the chat panel and the chapter edit form say so
- feat: chapter **content** is now editable from the UI (the edit form was title + outline only)
- fix: hand-edited chapters no longer disappear from RAG — a manual edit creates a new active version, and `SearchAsync` only reads the active version's chunks, so the chapter had no chunks at all. Author edits and re-activated versions are now embedded in the background via the new `ChapterIndexingService`
- fix: `ChapterVersion.HasEmbeddings` is actually set now — it was written as `false` at every call site and never updated, so the version history's indicator was always wrong
- refactor: extracted the embedding routine into `ChapterIndexer.IndexVersionAsync`, shared by the agents and the API; `EditorAgent` split into `ApplyMechanicalFixesAsync` and `RewriteAsync` so the orchestrator can pause between them
- refactor: dropped the unused `humanNotes` parameter from `ContinuityCheckerAgent.CheckAsync` — author guidance now reaches the Editor, not the Checker
- feat: new `ToggleField` switch component replaces the bare native checkbox for "Human-assisted generation" on the new-book form, book settings and the book overview

- feat: LLM calls that are cancelled or time out now record their token usage instead of vanishing — previously `OperationCanceledException` rethrew before anything was persisted
- feat: added `TokenUsageRecord.FailureReason` (migration `AddTokenUsageFailureReason`) storing why a call failed — `Cancelled by user`, `Timed out after {n}ms`, HTTP status codes, or exception type + message
- feat: Token Stats page gained a **Status** column (`❌ Failed` / `⏹ Cancelled`) with the failure reason shown inline beneath the row
- feat: failed calls now push over SignalR, so the Token Stats page updates live instead of only after a manual refresh
- fix: embedding failures in `GetRagContextAsync` and `IndexChapterAsync` now record a failed `Embedder` row (previously swallowed with no accounting)
- refactor: consolidated the five duplicated token-usage write sites in `AgentBase` into a single `RecordUsageAsync` helper
- fix: replaced the mojibake character in the Token Stats "Archive" button label
- feat: the three JSON planning agents (Characters, Plot Threads, Chapter Outlines) now keep whatever finished streaming when a run fails — the salvaged items are merged into the existing set, versioned, and snapshotted as `agent-partial`, so the content the author already watched appear on screen survives a timeout, a dropped connection, or Stop
- feat: added `PartialJson` — recovers the complete elements of a truncated JSON array (string/escape aware, skips reasoning tags and bracketed prose) and reports whether the array was ever closed
- feat: a re-run of any of the three agents now sends the already-saved (non-archived) characters, plot threads, or chapter outlines back to the LLM and asks it to refine and extend that set instead of starting from scratch
- fix: archived characters, plot threads, and chapters are no longer deleted by an agent re-run or a snapshot restore — `DeleteCharacterCardsAsync`, `DeletePlotThreadsAsync`, and `ReplaceChaptersAsync` now only touch active rows
- fix: a re-plan no longer wipes written prose — `ReplaceChaptersAsync` updates chapters matching by number in place, keeping their content, status, versions, and message links
- fix: an empty or cut-off planning response no longer wipes the book's existing characters, plot threads, or outlines; it is reported as a failure with whatever was salvaged kept
- test: 37 new unit tests covering partial-JSON salvage and the three planning parsers (103 total)
- fix: archived chapters no longer reach the planning pipeline or the Continuity Checker — both now load the book via the new `GetByIdWithActiveDetailsAsync`, whose chapter collection excludes archived rows (`GetByIdWithDetailsAsync` still returns everything, for the UI's archived sections)
- fix: archived chapters no longer appear in HTML, FB2, EPUB, or metadata exports, nor in the public book endpoint
- fix: Writer, Editor, and the pre-write Continuity Check now refuse to run on an archived chapter (`AgentBase.EnsureNotArchived`); the `write`/`edit` REST endpoints and the `write_chapter`/`edit_chapter` MCP tools reject the request up front instead of failing inside a fire-and-forget run
- fix: the `update_chapter`, `update_character`, and `update_plot_thread` MCP tools now refuse to modify archived rows
- test: 6 new unit tests pinning archived exclusion in the four export generators and the agent guard (109 total)

## v0.1.21 — 2026-07-25

- test: added `ABook.Tests` xunit project with 66 unit tests covering `EditorAgent` patch-application logic, `AgentBase` static helpers, `ContinuityCheckerAgent` report formatting, `TextChunker` chunking, and `BookExportService` Markdown/filename utilities
- ci: added `test` job to GitHub Actions workflow that runs unit tests before the Docker build

- fix: MCP `get_chapter` now rejects archived chapters so external LLM agents cannot use archived content for writing
- fix: removed redundant in-memory `IsArchived` filter in `BuildChapterSynopsesAsync` (DB query already excludes archived chapters)

- refactor: extracted `refreshTokenStats` callback in `BookContext` to eliminate duplicated token-stat mapping logic
- refactor: extracted `startAgentRun` helper in `BookContext` to collapse identical `handleWriteBook`/`handlePlanBook` bodies
- refactor: `isPhaseComplete` now reuses `phaseStatusKey` map instead of repeating the same switch
- refactor: `ReportAgentErrorAsync` in `AgentOrchestrator` now delegates to `AgentBase.ReportAgentErrorCoreAsync` — shared static core, no duplicate logic
- refactor: extracted `GetPlanningSkipFlags` helper in `AgentOrchestrator`; collapsed `StartPlanningAsync`/`ContinuePlanningAsync` into one private method
- refactor: extracted `FormatCharacterCard` helper in `ContinuityCheckerAgent` — used in both `BuildEstablishedFactsAsync` and `BuildStructuredContextAsync`
- perf: `GetAncestryBookIdsAsync` now uses a single recursive CTE instead of one query per ancestor
- perf: `CharactersAgent` and `PlotThreadsAgent` now batch-insert cards/threads and their initial versions in two `SaveChangesAsync` calls instead of 2N
- infra: added `AddCharacterCardsBatchAsync`, `AddCharacterVersionsBatchAsync`, `AddPlotThreadsBatchAsync`, `AddPlotThreadVersionsBatchAsync` to `IBookRepository`
- api: `getStreamBuffer`, `getModels`, `getCharacters`, `getPlotThreads` now use axios `params` consistently instead of manual `URLSearchParams`/string concatenation
- types: merged `CharactersSnapshotMeta` and `PlotThreadsSnapshotMeta` into `ContentSnapshotMeta`; old names kept as deprecated type aliases
- types: extracted `LlmSettings` base interface shared by `LlmConfig` and `LlmPreset`

## v0.1.20 — 2026-07-24

- infra: removed Semantic Kernel entirely; replaced with direct SDK calls per provider (OllamaSharp for Ollama, OpenAI SDK for OpenAI/GoogleAIStudio, custom SSE reader for OpenAICompatible)
- infra: introduced `OpenAICompatible` provider type (LMStudio, OpenRouter, vLLM, etc.) — streams raw SSE, captures both `content` and `reasoning_content` deltas, does not send `reasoning_effort`
- infra: new thin `ILlmChatClient` / `LlmStreamChunk` abstractions replace all SK types across agents and infrastructure
- infra: Ollama thinking tokens now sourced from native `Message.Thinking` field (via `Think = true`); JSON schema sent as native `Format` parameter
- infra: GoogleAIStudio now uses OpenAI SDK directly against Google's compat endpoint (`/v1beta/openai`) — no separate Google connector
- ui: `OpenAI Compatible` added to all provider dropdowns; `Reasoning effort` field hidden for `OpenAICompatible` (not sent by that provider); provider names now display human-readable labels
- fix: model list loading now works for OpenAI and OpenAICompatible providers; ModelsController handles OpenAICompatible via `/models` with optional Bearer token
- fix: API key is now optional for OpenAI and OpenAICompatible providers (useful for local/proxied endpoints)

## v0.1.19 — 2026-07-24

- fix: checker and editor messages now appear in the chat panel in real-time after each agent finishes; `StatusChanged("Done")` for Writer/Editor/ContinuityChecker now calls `refreshMessages()` alongside the chapter reload
- ui: agent message cards now always render as collapsible — first line is the summary header, details expand on click; `BuildEditorialFeedback` header changed to plain-text `✏️ Editorial Notes — N applied, M skipped` (also fixes malformed `)` when no skips); thinking header simplified to `💭 Thinking`
- fix: chapter view no longer shows ContinuityChecker streaming output (pre-write or post-write analysis) in place of chapter content; checker tokens are now discarded on the frontend (the analysis is saved to the chat panel as a SystemNote); also fixes hard-refresh restore incorrectly pulling checker output into the chapter area
- checker: chapter content is now sent to the LLM with `N | ` line-number prefixes so position hints are read directly from the source rather than estimated; `originalText` instructions strengthened to require 30+ char context and character-for-character verbatim copying
- editor: mechanical patch matching upgraded to a two-pass strategy (exact → smart-quote normalization); position window widened from ±3 to ±5 lines; ambiguous multi-matches resolved by closest-offset heuristic instead of being silently dropped; content pre-normalized before patching so apply-loop offsets are always valid
- CLAUDE.md: added workflow rules for release notes on every commit, date verification on the current version heading, no running outside Docker, and fixing compilation warnings

## v0.1.17 — 2026-07-15

- fix: presets page no longer showed an empty list on mount; added missing `getPresets()` call so the Presets page loads user-owned + global presets from the server (same API as BookSettings/GlobalSettings)
- editor: patch-then-creative flow with new "rewrite" issue type for intra-chapter inconsistencies that need creative rewording instead of mechanical patches
- checker: INTRA-CHAPTER CONSISTENCY SCAN detects same-character contradictions across paragraphs (clothing shifts, timeline impossibilities) and flags them as rewrite issues
- writer: added intra-chapter consistency rules to prevent the LLM from introducing contradictions within a single chapter
- editor: position-first matching with ±3 line window; Position is now nullable since LLM-generated line numbers are unreliable
- ui: per-chapter "🗑 Clear" button in Chapters view (clears content, keeps outline); Book sidebar chapters now use circle badges visible when collapsed; global thin overlay scrollbar

## v0.1.16 — 2026-07-15

- ui: unified page headers across all pages with `.page-header` + `<h2>` pattern (replacing five separate styles); consistent title sizing and spacing everywhere
- ui: all archive/delete actions use unified red ghost style (`.btn-archive`) — Characters, Plot Threads, Chapters cards, ChatPage, Token Stats, ChapterView
- ui: ChatPage restructured to render as normal content; message cards use `book-list-card` layout with type-specific left-border accents; nav item renamed "Agent Messages"
- ui: New Book form integrated inline into Books page; preset form at top of page with model-loading functionality matching BookSettings LLM config
- ui: chapter status badge moved into action buttons bar below header; Clear Chapter and phase-action controls removed from Overview (archiving covers that)
- css: removed dead CSS rules — old header selectors, chat-panel rules, book-detail mobile layout, reader-content/reader-chapter-nav
- docs: completed Azure OpenAI removal from README — removed the provider row from LLM Providers table, updated feature bullet and env-var docs to only list Ollama/OpenAI/Google AI Studio; added "Removed providers" callout block explaining both Azure and LM Studio removals with migration paths (OpenAI + custom endpoint)
- docs: corrected `LlmProvider.LMStudio` note in AGENTS.md — enum value was actually deleted from `Enums.cs`, not just removed from the factory. Added warning that EF Core will fail on old DB rows with provider=4
- docs: updated three `OllamaController` references in AGENTS.md (Phase 2 controller list, Relevant Files file list, Ollama model management note) to point to `ModelsController` which absorbed this functionality
- docs: corrected ProcessChapterAsync workflow description in AGENTS.md — removed the "final informational Check" step since it was actually deleted from the code; patches are deterministic so no re-check is needed

- refactor: extracted shared MCP tool helpers into new `McpToolBase` abstract class; all four MCP tool classes (`UserMcpTools`, `AgentMcpTools`, `BookMcpTools`, `ContentMcpTools`) now inherit from it, eliminating ~40 lines of duplicated `CurrentUserId()` and `GetOwnedBookAsync()` / `EnsureBookOwnershipAsync()` boilerplate
- refactor: extracted `ControllerExtensions.RequireBookOwnershipAndLoadAsync` overload that returns both the ownership error and the loaded `Book` in a tuple; eliminates redundant re-fetches in `BooksController` actions like `Update` and `GetDefaultPrompts`
- refactor: refactored all 9 book-scoped ownership checks in `BooksController` to use `ControllerExtensions.RequireBookOwnershipAsync` / `RequireBookOwnershipAndLoadAsync` consistently, replacing inline `GetById + null-check + UserId comparison` blocks (~21 lines of boilerplate removed)
- fix: removed unused `HasPending(int bookId)` and `GetPendingTask(int bookId)` methods from `AgentRunStateService` — they had no callers
- fix: removed `StopWorkflowAsync` from `IAgentOrchestrator` interface and its implementation in `AgentOrchestrator`; the `AgentController.Stop` action calls `_runState.CancelRun(bookId)` directly, making the wrapper redundant
- fix: removed unused `GetRunStatusAsync(int bookId)` from `IAgentOrchestrator` — UI reads agent status via `AgentRunStateService.GetStatus` instead
- refactor: removed `AzureOpenAI` from the `LlmProvider` enum (was never implemented, only reserved for future use); updated `LlmProviderFactory`, `AGENTS.md`, README.md env-var docs, and frontend `PROVIDERS` list to match
- docs: synced documentation (`AGENTS.md`, `README.md`) with the AzureOpenAI removal from the provider enum

- fix: agent run crash recovery — `AgentController.RunInBackground` no longer silently drops exceptions (`_ = ex;` removed); unexpected errors now log at Error level and force a terminal in-memory status so the book stops appearing stuck on "Running" forever; added `TryRemoveRunId` to `AgentRunStateService` for cleanup
- fix: Ollama pull SSE endpoint — cancelled pulls now emit a Debug-level log (`Ollama pull cancelled by client`) instead of silently swallowing, making "pull appears to hang" issues debuggable
- fix: error surfacing reliability — `ReportErrorAsync` (AgentBase) and `ReportAgentErrorAsync` (AgentOrchestrator) both now log at Error level when DB persistence or SignalR notification fails; previously these nested try/catches swallowed everything silently so an agent could fail without the user ever knowing
- fix: chapter skip visibility — `ProcessChapterAsync` promotes "already Done" skip from LogDebug to LogInformation so it appears in production logs and operators can trace workflow execution
- fix: answer submission diagnostics — `ResumeWithAnswerAsync` now logs Warning-level messages when a submitted answer is silently dropped (null messageId or already-resolved message); previously these race conditions were invisible to debugging
- fix: embedding index failure logging — `WriterAgent.IndexChapterAsync` and `EditorAgent.IndexChapterAsync` now log at Warning level with exception details instead of `{ /* non-fatal */ }`; RAG degradation is now visible in logs
- security: vector search error no longer leaks raw exception message to client — returns generic `"Vector search unavailable."` instead; internal errors logged server-side at Error level
- refactor: extracted duplicated `CheckOwnershipAsync` (~20 lines × 5 controllers) into shared static `ControllerExtensions.RequireBookOwnershipAsync(this, bookId, _repo)` in new `Controllers/ControllerExtensions.cs`; removed the private method from StoryBibleController, CharactersController, ChaptersController, and PlotThreadsController
- refactor: extracted 4× repeated human-assisted pause block in `RunPlanningPipelineAsync` into private `ApplyHumanAssistedNoteAsync(...)` helper; also simplified by removing redundant `qaStr` variable in favour of direct `qaContext.ToString()` calls
- fix: null chapter fallback logging — `ProcessChapterAsync` now emits a Warning when `GetChapterAsync` returns null and falls back to cached data, making stale-state bugs detectable
- feat: checker catches four issue types — `continuity`, `grammar`, `repetition`, and `style` — each returned as a structured JSON patch with verbatim `originalText` (context-rich, min ~20 chars), `replacementText`, and an optional 1-indexed line-number hint for disambiguation
- feat: EditorAgent split into two focused methods — `ApplyPatchesAsync` handles checker patches mechanically (no LLM call) using IndexOf-first matching with whitespace normalization (`CRLF→LF`, trailing-space trim per line); `EditWithLlmAsync` handles manual edits / MCP tools via the creative LLM path
- feat: patch application uses end-first ordering so earlier replacements don't corrupt character offsets for later patches; position field used as a secondary hint only when IndexOf finds multiple matches on the same text, and only if the original text is confirmed present on that target line
- feat: editorial feedback message grouped by issue type (continuity / grammar / repetition / style) shows `original → replacement` inline plus description per fix; unapplied patches reported factually with specific skip reason (no verbatim text provided / text not found in chapter / ambiguous — multiple matches and position did not confirm)
- refactor: removed the Final Check step from `ProcessChapterAsync`; patches are deterministic so re-checking is unnecessary, failures surfacing in chat panel instead

## v0.1.15 — 2026-07-14

- refactor: eliminated all non-streaming LLM calls across the agent engine — `GetCompletionAsync` (AgentBase) removed entirely; QuestionAgent, ContinuityChecker.PreWriteCheckAndFixAsync, and ContinuityChecker.CheckAsync now use `StreamResponseAsync` exclusively. All 4 prior call sites replaced with streaming; JSON parsing still works on the fully-accumulated response after streaming completes
- feat: upfront Q&A preview — QuestionAgent posts a single overview message listing ALL upcoming clarifying questions before presenting them one-by-one, so the user is prepared to what's coming (planner role, question type); individual questions still appear via AskUserAndWaitAsync for answer/skip per item
- refactor: cleaned up reasoning/thinking content extraction in `AgentBase.StreamResponseAsync` — removed per-chunk array allocation (`new[] { ... }`) inside the streaming loop; consolidated metadata key check to single canonical key `ReasoningContent` with short-circuit evaluation; simplified merge comment for clarity. No functional change, same behavior as prior v0.1.15 release.

## v0.1.14 — 2026-07-14

- feat: structured JSON output via typed schemas — planning agents (Story Bible, Characters, Plot Threads, Chapter Outlines) and Continuity Checker now use `CreateJsonSchemaFormat` with precise JSON schemas instead of generic `jsonMode: true`; prevents LLM type mismatches (e.g. object vs array)
- feat: empty-response guard on planning agent parsers — StoryBibleAgent, CharactersAgent, PlotThreadsAgent, PlannerAgent (chapter outlines) now throw a clear `FormatException` when the LLM returns no JSON data at all
- break: removed Anthropic provider — `AnthropicProviderStrategy.cs` deleted; `LlmProvider.Anthropic` removed from enum. Users who previously relied on Anthropic can achieve similar functionality by using OpenAI provider with an OpenAI-compatible proxy endpoint (e.g. LiteLLM)
- fix: improved OpenAI API key validation in provider strategies — clearer error messages when no endpoint is set and no API key is provided

## v0.1.13 — 2026-07-13

- feat: Library redesigned with full sidebar layout (same style as rest of app); download buttons moved to sidebar; chapter list in sidebar uses circular number badges; each chapter is a separate route (`/library/:bookId/chapters/:chapterId`); navigating to `/library/:bookId` auto-redirects to the first chapter; unauthenticated users are now redirected to `/library` instead of `/login`

## v0.1.12 — 2026-07-12

- feat: LLM thinking/reasoning content is now captured and saved as an agent message — supports `<think>…</think>` / `<thinking>…</thinking>` tags (DeepSeek-R1, Qwen3, etc.) and vendor metadata keys (`ReasoningContent`, `Thinking`, etc.) in both streaming and non-streaming calls; saved as a `SystemNote` with a 💭 prefix; UI refreshes via a new `MessagesUpdated` SignalR event
- feat: agent message cards in the chat panel are now collapsible `<details>` elements — long messages (>200 chars) are collapsed by default showing a plain-text content preview; a chevron rotates to indicate open/closed state

- feat: public mode — new `PublicMode` config flag (`appsettings.json` / env var) toggles anonymous access to a public library; `PublicController` (`/api/public/*`) exposes config, genre list, paginated/filterable book list, single book detail, and HTML/FB2/EPUB export, all without cookie auth when enabled
- feat: public Library page (`/library`) — paginated list of books filterable by author display name, genre, and exact written-chapter count; shows a login prompt for unauthenticated users when public mode is off; shows the current user's own books when logged in and public mode is off
- feat: public Book Reader page (`/library/:bookId`) — left-hand chapter navigation panel, prev/next buttons, and HTML/FB2/EPUB download buttons backed by the public export endpoint
- feat: user display names — `AppUser.DisplayName` (nullable, migration `AddDisplayName`) lets a user set a public-facing author name via a new "Profile" section at the top of Global Settings; falls back to the login username everywhere it's shown (author byline in Library, export bylines)
- feat: prev/next chapter navigation added to the private `ChapterView` page (mirrors the reader page behaviour)
- feat: genre is now treated as a comma-separated list — `BooksController` normalizes (trims each item, rejoins with `, `) on create/update; Dashboard genre field shows a "Fantasy, Adventure" placeholder + hint; Library page offers a genre dropdown populated from `/api/public/genres`
- feat: BETA badge — small red uppercase badge next to the version pill in the sidebar
- refactor: extracted all HTML/FB2/EPUB/metadata export generation out of `ExportController` into a new scoped `BookExportService`; `ExportController` is now a thin authenticated wrapper and `PublicController` reuses the same service for anonymous exports
- fix: `UserDto` now returns `displayName` (falling back to `username`) so login/register responses are consistent with `GET /api/auth/me`; previously login/register returned no `displayName`, causing `user.displayName` to be undefined until the next page reload

## v0.1.11 — 2026-06-27

- fix: continuation books — planning agents now receive full prior-book context (chapter synopses + richer character personality/arc fields in `BuildAncestorPlanningReferenceAsync`); QuestionAgent upfront Q&A skips already-established world-building for continuations
- fix: checker → mechanical patch apply — `ContinuityCheckerAgent` prompts now produce verbatim `originalText`/`replacementText` per issue; `EditorAgent` applies patches mechanically via `string.IndexOf` (no LLM call when checker issues exist); human notes collected before checker and fed to it; no redundant Final Check pass
- fix: agent messages no longer bleed into chapter content — `PreWriteCheckAndFixAsync` uses `GetCompletionAsync` (non-streaming) to avoid emitting tokens to the chapter view; `StreamResponseAsync` gains optional `stopStreamingAt` regex to halt streaming before editorial-notes sections
- fix: duplicate content in Characters/PlotThreads/Chapters pages — persisted lists are hidden while the corresponding planning stream is active (`{!charactersStream && ...}`, `{!plotThreadsStream && ...}`, `!(plannerBuffer && runStatus?.role === 'ChaptersAgent')`)
- fix: stream buffer not restored after hard-refresh in `ChapterView` — `useRestoreStream` now receives the active `agentRole` computed from `runStatus`; `AgentRunStateService.GetStreamBufferContent` with `agentRole=null` scans all buffers to find a non-empty one for the given book+chapter

## v0.1.10 — 2026-06-26

- feat: add book continuation lineage (`Books.BaseBookId`, `Books.SettingsCopiedAt`) with self-FK migration `AddBookBaseLineage`
- feat: extend `POST /api/books` with optional `baseBookId`; creating from a base book now copies language, human-assisted mode, target chapter count, all 7 system prompts, and book-scoped LLM configuration
- feat: make RAG ancestry-aware — vector search now supports scoped book IDs, and descendant books query embeddings across full ancestor chains (parent, grandparent, etc.)
- feat: inject ancestor Story Bible / Characters / Plot Threads as reference context into planning generation (Story Bible, Characters, Plot Threads, Chapter Outlines)
- feat: add UI support for continuation creation and lineage display in Dashboard, Overview, and Book Settings

## v0.1.9 — 2026-06-07

- fix: add StoryBible include in GetByIdWithDetailsAsync (was returning null for StoryBible)
- fix: add silent-skip logging for already-Done chapters in ProcessChapterAsync
- fix: remove HasData seed from LlmConfiguration in AppDbContext (handled by Program.cs UpsertLlmConfigAsync)
- fix: add AsSplitQuery to GetByIdWithDetailsAsync to avoid Cartesian explosion
- fix: add appsettings.Local.example.json to .gitignore
- fix: remove deprecated IndexChapterAsync from WriterAgent
- fix: extract DefaultChunkSize and DefaultOverlap constants in TextChunker
- fix: add explicit HasMany mappings for Book entity in AppDbContext
- docs: document API key plaintext limitation, singleton scaling limitation, approximate token counting, MEAI migration path, OpenTelemetry TODO

## v0.1.8 — 2026-05-09

- feat: PWA support — app is now installable (add to home screen / desktop); service worker precaches static assets and serves offline fallback; `sw.js` and `manifest.webmanifest` generated into `wwwroot/` at build time
- feat: optional browser notifications (in-tab/background) for `AgentQuestion`, `AgentError`, and workflow completion events; opt-in toggle in Global Settings; fires only when the browser tab is in the background
- feat: `PwaUpdatePrompt` component — shows a dismissable bottom-right banner when a new app version is deployed, prompting the user to reload
- feat: site favicon updated to `pwa-192x192.png` (PNG replaces SVG); `apple-touch-icon` also points to the same image

## v0.1.7 — 2026-05-09

- fix: Embedder `TokenUsageRecord` rows now populate `Endpoint` and `ModelName` (using `config.Endpoint` and `config.EmbeddingModelName`) in all three creation sites — `GetRagContextAsync`, `IndexChapterVersionAsync` (AgentBase), and the legacy indexing helper in WriterAgent

## v0.1.6 — 2026-05-08

- fix: chapter outlines not persisted after planning — replaced per-chapter `AddChapterAsync` loop with atomic `ReplaceChaptersAsync` (single DB transaction); a mid-loop failure can no longer leave the DB in a partially-saved state
- fix: planning streaming preview flashes empty briefly after completion — `plannerBuffer` is now cleared only after `refreshBook()` resolves (not before), so chapter cards appear directly without an intermediate empty state; also added `.catch` to always clear `runStatus` even on network errors

## v0.1.5 — 2026-05-08

- fix: chapters disappear after planning completes — `WorkflowProgress(isComplete=true)` now clears `runStatus` only AFTER `refreshBook()` resolves, so the "No chapters yet" empty state can never flash while chapters are still loading

## v0.1.4 — 2026-05-08

- fix: "Clear All" chapters button now works — `Chapter` TS interface gains `isArchived`, sidebar and Chapters list filter archived chapters out so they disappear visually after archiving
- feat: archive/restore individual chapters — 🗄 button on each chapter card in the Chapters list and in ChapterView header; archived chapters appear in a collapsible "Show archived" section with ♻ Restore and 📜 History buttons
- fix: version history (📜) now available for archived characters and plot threads in their "Show archived" sections

## v0.1.3 — 2026-05-08

- fix: complete `[JsonIgnore]` coverage on all reverse/parent navigation properties — added `Book.User`, `AppUser.ApiToken`, `CharacterCardVersion.CharacterCard`, `PlotThreadVersion.PlotThread`; also marks `AppUser.ApiToken` non-serializable for security


- fix: concurrent RAG queries caused EF Core "second operation" and identity-map key conflicts — `PgvectorVectorStoreService` now creates a fresh `DbContext` per operation via `IDbContextFactory`; `WriterAgent` and `EditorAgent` RAG queries are now sequential to prevent concurrent `SaveChangesAsync` on the shared scoped `BookRepository`
- fix: added `[JsonIgnore]` to all reverse navigation properties (`Book`, `Chapter`, `User` references and collection navprops on `Book`/`Chapter`) to prevent infinite dependency trees during serialization; also hide `PasswordHash` on `AppUser`

## v0.1.1 — 2026-05-08

- fix: chapter list and book list in the sidebar now scroll with the panel instead of having their own nested scrollbars

## v0.1.0 — 2026-05-08

Initial public release.

- Multi-user agentic book-writing app with cookie-based authentication
- Four AI agent pipeline: Story Bible → Characters → Plot Threads → Chapter Outlines → Write → Edit → Continuity Check
- Pluggable LLM providers: Ollama, OpenAI, Azure OpenAI, Google AI Studio, Anthropic (via proxy)
- Per-book and global LLM configuration with credential presets
- Human-assisted mode: agents pause to ask clarifying questions before and between phases
- PostgreSQL storage with pgvector embeddings for RAG-based context retrieval
- Durable run persistence: agent runs survive server restarts
- Export: HTML, FB2, EPUB, and metadata HTML
- Per-item version history for characters, plot threads, chapters, and planning phases
- Token usage statistics per book and per agent
- MCP server embedded in API for external tool integration (Claude Desktop, VS Code Copilot)
- React SPA served as static files from ASP.NET Core wwwroot (single Docker container)
- Multi-platform Docker image (linux/amd64, linux/arm64)
- Soft-archive for agent messages and token records
- Anti-repetition system for Writer/Editor/Continuity Checker agents
