# Save State Test

Follow the root AGENTS.md and [local docs](docs/index.md). Preserve the experiment. Keep state in KSA's module state list and use only its native module methods for persistence. Do not patch save/load, replace serializers or introduce a parallel store. Run the channels scenario and inspect both XML files after any change to registration, module state or editing.
