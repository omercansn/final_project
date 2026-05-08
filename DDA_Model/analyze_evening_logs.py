import json
import os

log_file = (
    r"c:\Users\ASUS\Desktop\les notes de la classe 4\final_project"
    r"\DDA_Model\logs\pdda_windows.jsonl"
)

if not os.path.exists(log_file):
    print(f"Error: {log_file} does not exist.")
    exit(1)

output_lines = []
output_lines.append("# Detailed Game Log Analysis (23:00 Onwards)\n")

with open(log_file, 'r', encoding='utf-8') as f:
    for line in f:
        if not line.strip():
            continue
        try:
            data = json.loads(line)
            ts = data.get("ts", "")
            if "2026-04-28 23:" in ts:
                window = data.get("window")
                stress = data.get("stress", 0.0)
                valence = data.get("valence", 0.0)
                before = data.get("before", {})
                after = data.get("after", {})
                state = data.get("state", {})
                
                b_spawn = before.get("spawn_interval", 2.0)
                a_spawn = after.get("spawn_interval", 2.0)
                if a_spawn > b_spawn:
                    action = "ALLEGER (Easier)"
                elif a_spawn < b_spawn:
                    action = "INTENSIFIER (Harder)"
                else:
                    action = "MAINTENIR (Maintain)"
                    
                output_lines.append(f"### Window {window} ({ts})")
                output_lines.append(f"- **Action:** {action}")
                output_lines.append(f"- **Stress:** `{stress:.4f}` | **Valence:** `{valence:.4f}`")
                output_lines.append(
                    f"- **Difficulty:** Spawn: `{b_spawn:.1f}s` -> "
                    f"`{a_spawn:.1f}s` | Max Enemies: "
                    f"`{before.get('max_active_enemies')}` -> "
                    f"`{after.get('max_active_enemies')}`"
                )
                output_lines.append(
                    f"- **State:** Acc: `{state.get('accuracy')*100:.1f}%` | "
                    f"Dmg: `{state.get('damage_taken')}` | "
                    f"TTK: `{state.get('time_to_kill'):.1f}s` | "
                    f"Surv: `{state.get('survival_time'):.2f}s`"
                )
                output_lines.append("\n---\n")
        except Exception as e:
            pass

artifact_path = (
    r"c:\Users\ASUS\.gemini\antigravity\brain"
    r"\a0c1a8ab-cd48-4f8e-b66c-ad1cc43e0f85\evening_log_analysis.md"
)
with open(artifact_path, 'w', encoding='utf-8') as out:
    out.write("\n".join(output_lines))

print(f"Analysis successfully written to {artifact_path}")
