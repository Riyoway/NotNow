import path from 'node:path'
import { inspectShell } from './workload.js'

// This is deliberately a recognizer, not an interpreter for arbitrary source code.
const shellTools = /^(?:bash|powershell|shell|terminal|run_terminal_cmd|run_shell_command|execute_command|exec_command|shell_command|run_command|run_in_terminal|run_terminal_command)$/i

function desktop(command) {
  const cmd = command.toLowerCase()
  if (/^notnow(?:\.cmd)?\s+(?:check|pending|status|defer|resume|hold|remind|skip|cancel|done|claim|doctor)\b/.test(cmd) &&
      !/[;&|$\x60\n\r]/.test(cmd)) return 'safe'
  if (/\b(sendkeys|sendinput|setcursorpos|keybd_event|mouse_event|pyautogui|pynput|xdotool|ydotool|cliclick|autohotkey|nircmd|wscript\.shell)\b/.test(cmd)) return 'input'
  if (/\b(setforegroundwindow|appactivate|bringwindowtotop|switchtothiswindow|wmctrl|activate application)\b/.test(cmd)) return 'focus'
  if (/\b(screencapture|copyfromscreen|grabclipboard|imagegrab|gdigrab|snippingtool|scrot|gnome-screenshot|grim|import -window root|screenshot-desktop)\b/.test(cmd)) return 'capture'
  if (/\b(notify-send|new-burnttoastnotification|show-balloon(?:tip)?|messagebox|display notification|display dialog|toastnotification|msg\.exe|zenity)\b/.test(cmd)) return 'notification'
  if (/--headed\b|--no-headless\b|headless\s*[:=]\s*false\b|playwright\s+(?:codegen|show-report|open|test[^;&|\r\n]*(?:--ui\b|--debug\b))|cypress\s+open\b|pwdebug=1/.test(cmd)) return 'browser'
  const single = !/[;&|\n\r]/.test(cmd)
  const browser = /\b(chrome|msedge|firefox|chromium|brave|google-chrome|google-chrome-stable|opera|iexplore)(?:\.exe)?(?=["'\s]|$)/.test(cmd)
  const headless = /--headless(?:[=\s]|$)|headless\s*[:=]\s*true\b/.test(cmd) && !/--headless=false/.test(cmd)
  const launch = /(?:^|[\n;&|]\s*|\s)(?:start(?:-process)?|invoke-item|ii|explorer(?:\.exe)?|xdg-open|open|sensible-browser|startfile|explorer\.exe)\s+|\b(?:os\.startfile|webbrowser\.open|shell\.openexternal|rundll32[^\n]*fileprotocolhandler)\b/.test(cmd)
  if (single && headless && (browser || /playwright|puppeteer|selenium|agent-browser/.test(cmd))) return 'headless'
  if (browser || /\bwebbrowser\.open\b/.test(cmd) || (launch && /https?:|\.html?\b/.test(cmd)) || /\bagent-browser\s+(?:open|click|type)\b/.test(cmd)) return 'browser'
  if (launch && !(/\s-windowstyle\s+hidden\b/.test(cmd) && single) ||
      /\b(notepad|calc|mspaint|devenv|windbg|x64dbg|electron|winword|excel|powerpnt|outlook)(?:\.exe)?(?:\s|$)|(?:^|[;&|]\s*)code(?:\.cmd)?\s+|(?:dotnet|npm)\s+run\s+.*--gui\b/.test(cmd))
    return 'gui'
  if (/\bplaywright\s+test\b|\bcypress\s+run\b/.test(cmd)) return 'headless'
  return 'safe'
}

export function classify(tool, args, cfg, cwd) {
  return assess(tool, args, cfg, cwd).kind
}

export function assess(tool, args, cfg, cwd = process.cwd()) {
  if (!Object.hasOwn(cfg.tools, tool) && (shellTools.test(tool) || /__(?:run_shell_command|execute_command|exec_command|run_command)$/i.test(tool))) {
    const text = typeof args === 'string' ? args : args?.command ?? args?.cmd ?? args?.script
    const dir = args?.workdir ?? args?.working_directory ?? args?.cwd ?? args?.directory
    const root = typeof dir === 'string' ? path.resolve(cwd,dir) : cwd
    const command = Array.isArray(text) ? text.map(s => /\s/.test(s) ? JSON.stringify(s) : s).join(' ') : String(text ?? '')
    return inspectShell(command,root,desktop)
  }
  return {kind:named(tool,cfg)}
}

function named(tool,cfg) {
  if (Object.hasOwn(cfg.tools, tool)) return cfg.tools[tool]
  const name = tool.toLowerCase().replaceAll('-', '_')
  if (/screenshot|capture_screen|desktop_capture|screen_capture|record_screen|capture_desktop/.test(name)) return 'capture'
  if (/set_foreground|activate_window|focus_window|switch_window|bring_to_front/.test(name)) return 'focus'
  if (/notification|send_toast|show_popup|__notify$/.test(name)) return 'notification'
  if (/computer_use|__computer$|^computer$|__cua(?:_|$)|mouse|keyboard|press_key|send_keys|desktop_click|desktop_type|^(?:click|type_text|key_press|hotkey)$|__desktop__(?:click|type|scroll|drag|key)/.test(name)) return 'input'
  if (/playwright|browser|claude_in_chrome|chrome_devtools|tabs_create_mcp|open_url/.test(name)) return 'browser'
  if (/launch_app|open_app|open_window|debug_start|start_debugging/.test(name)) return 'gui'
  return 'safe'
}

// Give a human enough detail to review common requests without retaining arguments.
export function describe(kind, tool, args) {
  if (shellTools.test(tool)) {
    const cmd = String(args?.command ?? args?.cmd ?? args ?? '')
    if (kind === 'browser' && /\bplaywright\b/i.test(cmd)) return 'Run visible Playwright automation'
    if (kind === 'browser' && /\bcypress\b/i.test(cmd)) return 'Open interactive Cypress tests'
    if (kind === 'browser' && /https?:/i.test(cmd)) return 'Open a link in a visible browser'
    if (kind === 'heavy' && /\bdocker\b/i.test(cmd)) return 'Build a container image'
    if (kind === 'gui' && /windbg|devenv|x64dbg/i.test(cmd)) return 'Launch interactive debugging'
  }
  return kind + ' via ' + tool.replace(/[^a-zA-Z0-9_.:-]/g, '_').slice(0,90)
}
