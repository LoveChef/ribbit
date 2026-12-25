# Microsoft Store submission

Text to paste into Partner Center.

## Product

- Name: Ribbit (if taken: "Ribbit Desktop Agent")
- Category: Productivity
- Price: Free
- Privacy policy URL: https://lovechef.github.io/ribbit/privacy.html
- Website: https://lovechef.github.io/ribbit/
- Support: https://github.com/LoveChef/ribbit/issues
- Uses live generative AI: **Yes**

## Description (English)

Requires your own Anthropic API key from platform.claude.com. API use is billed by Anthropic.

Ribbit is a small floating frog that uses your PC for you. Ask in text or by voice. It can look at your screen, and after you allow a task it moves the mouse and types to carry it out. Press Esc twice, or grab the mouse, to stop it.

Replies and actions are generated live by AI (Anthropic's Claude models) and can be wrong, so watch what it does. Messages and screenshots are sent to Anthropic. Ribbit is an unofficial open-source project and is not made by or affiliated with Anthropic.

## Description (Swedish)

Kräver en egen API-nyckel från platform.claude.com. Anthropic tar betalt för användningen.

Ribbit är en liten svävande groda som sköter datorn åt dig. Skriv eller prata. Den kan titta på skärmen, och när du har godkänt en uppgift flyttar den musen och skriver för att utföra den. Tryck Esc två gånger, eller ta tag i musen, för att stoppa.

Svar och åtgärder skapas i realtid av AI (Anthropics Claude-modeller) och kan bli fel, så håll koll på vad den gör. Meddelanden och skärmbilder skickas till Anthropic. Ribbit är ett inofficiellt projekt med öppen källkod och är varken skapat av eller knutet till Anthropic.

## Search terms (max 7)

AI agent; desktop assistant; computer use; PC automation; AI assistant; screen assistant; voice control

## runFullTrust justification

Ribbit is a .NET WPF desktop app. It needs full trust to capture the screen, send mouse and keyboard input for tasks the user has explicitly allowed, register global hotkeys and show a tray icon.

## Notes for certification

1. Start Ribbit. The frog appears at the bottom right with a setup window.
2. Paste this test API key: PASTE-A-TEST-KEY-HERE
3. Ask "Open Notepad and write a shopping list", then choose Allow.
4. Press Esc twice to stop at any time.

Ribbit controls the mouse and keyboard only after the user allows the task, one task at a time. Reports of inappropriate AI output: Settings (gear) → Report a problem or response.

## Before submitting

- The certification key is real and costs money. Create a separate one with a low spend limit, paste it only into Partner Center, and revoke it after approval.
- Read the GitHub issues: the Store requires you to act on reports of inappropriate AI output.
