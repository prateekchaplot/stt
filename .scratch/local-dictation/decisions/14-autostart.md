# Decide autostart / launch-on-boot behavior

Type: grilling
Status: open

## Question

Should the tool launch on boot, and by what mechanism — Task Scheduler logon task, Startup folder shortcut, or registry Run key — given the stack from ticket 04 (WinForms tray app, self-contained single-directory publish, lazy-load resident model)? If it autostarts, revisit the model-load strategy: eager-load at boot (instant first Toggle, ~2 GB VRAM held all day) vs the decided lazy-load-on-first-Toggle. Also: tray presence at logon, and recovery when autostart misbehaves. Resolve in a grilling session.
