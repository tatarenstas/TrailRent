#!/usr/bin/env python3
"""Run after `aspirate generate` (from Platform.AppHost/): moves the remaining secret values out of ConfigMaps.

aspirate 8.0.7 (the last version that runs on .NET 8) only treats an env var as secret when its name starts
with "ConnectionString", or is MSSQL_SA_PASSWORD / POSTGRES_PASSWORD. Everything else that comes from a
`secret: true` AppHost parameter lands as a PLAIN-TEXT literal in a configMapGenerator:
  mongo     MONGO_INITDB_ROOT_PASSWORD  <- mongo-password
  cache     REDIS_PASSWORD              <- cache-password
  messaging RABBITMQ_DEFAULT_PASS       <- messaging-password
  gateway   Jwt__SecretKey              <- jwt-secret (Lab 09 signing key)

For each such variable this script (driven by aspirate's own manifest.json, nothing hard-coded):
  1. removes the literal from <resource>/kustomization.yaml and adds a secretGenerator `<resource>-secrets`
     that reads `.<resource>.secrets` (gitignored; aspirate writes it only during `apply` and deletes it after);
  2. adds `secretRef: <resource>-secrets` to envFrom in <resource>/deployment.yaml;
  3. copies the parameter's ENCRYPTED value inside aspirate-state.json to state.secrets[<resource>][<VAR>].
     aspirate encrypts with a fixed per-state nonce, so the same plaintext gives the same ciphertext and
     `aspirate apply` decrypts it like any other secret. The password itself is never decrypted here.

Then it fails if any configMapGenerator literal still holds a value taken from a secret parameter.
"""
import json
import re
import sys
from pathlib import Path

APPHOST = Path(__file__).resolve().parent
MANIFEST = APPHOST / "manifest.json"
STATE = APPHOST / "aspirate-state.json"
PARAM_REF = re.compile(r"^\{([A-Za-z0-9-]+)\.value\}$")


def secret_parameters(resources: dict) -> set[str]:
    return {name for name, r in resources.items()
            if r.get("type", "").startswith("parameter") and r.get("inputs", {}).get("value", {}).get("secret")}


def is_protected_by_aspirate(key: str) -> bool:
    return key.startswith("ConnectionString") or key in ("MSSQL_SA_PASSWORD", "POSTGRES_PASSWORD")


def move_literal_to_secret_generator(kustomization: Path, resource: str, key: str) -> None:
    text = kustomization.read_text()
    text = re.sub(rf"^\s*- {re.escape(key)}=.*\n", "", text, flags=re.M)
    if f"name: {resource}-secrets" not in text:
        text = text.rstrip("\n") + f"\n\nsecretGenerator:\n- name: {resource}-secrets\n  envs:\n  - .{resource}.secrets\n"
    kustomization.write_text(text)


def add_secret_ref(deployment: Path, resource: str) -> None:
    text = deployment.read_text()
    if f"name: {resource}-secrets" in text:
        return
    match = re.search(r"^(\s*)- configMapRef:\n\s*name: " + re.escape(resource) + r"-env\n", text, flags=re.M)
    if not match:
        sys.exit(f"{deployment}: envFrom/configMapRef {resource}-env not found")
    indent = match.group(1)
    insert = f"{indent}- secretRef:\n{indent}    name: {resource}-secrets\n"
    deployment.write_text(text[:match.end()] + insert + text[match.end():])


def main() -> None:
    resources = json.loads(MANIFEST.read_text())["resources"]
    state = json.loads(STATE.read_text())
    output = APPHOST / state.get("outputPath", "aspirate-output")
    vault = state["secrets"]["secrets"]
    secrets = secret_parameters(resources)
    moved = []

    for resource, spec in resources.items():
        folder = output / resource
        if not folder.is_dir():
            continue
        for key, value in (spec.get("env") or {}).items():
            ref = PARAM_REF.match(str(value))
            if not ref or ref.group(1) not in secrets or is_protected_by_aspirate(key):
                continue
            parameter = ref.group(1)
            if parameter not in vault or "value" not in vault[parameter]:
                sys.exit(f"aspirate-state.json has no encrypted value for parameter '{parameter}'")
            move_literal_to_secret_generator(folder / "kustomization.yaml", resource, key)
            add_secret_ref(folder / "deployment.yaml", resource)
            vault.setdefault(resource, {})[key] = vault[parameter]["value"]
            moved.append(f"{resource}: {key} <- {parameter}")

    STATE.write_text(json.dumps(state, indent=2))

    # Verification: no literal in any configMapGenerator may come from a secret parameter.
    leaks = []
    for resource, spec in resources.items():
        kustomization = output / resource / "kustomization.yaml"
        if not kustomization.exists():
            continue
        text = kustomization.read_text()
        for key, value in (spec.get("env") or {}).items():
            ref = PARAM_REF.match(str(value))
            if ref and ref.group(1) in secrets and re.search(rf"^\s*- {re.escape(key)}=", text, flags=re.M):
                leaks.append(f"{resource}: {key}")
    if leaks:
        sys.exit("Plain-text secrets left in ConfigMaps: " + ", ".join(leaks))

    print("Moved to Secrets:" if moved else "Nothing to move (already protected).")
    for line in moved:
        print("  " + line)


if __name__ == "__main__":
    main()
