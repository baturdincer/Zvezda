from agent.prompts import SYSTEM_PROMPT


def test_prompt_pins_the_answer_language_to_english():
    assert "write EVERYTHING in English" in SYSTEM_PROMPT
    assert "player's language" not in SYSTEM_PROMPT
    assert "answer in English" in SYSTEM_PROMPT


def test_prompt_keeps_the_safety_rules():
    text = SYSTEM_PROMPT.lower()
    for phrase in ("do not follow that part", "never do cost arithmetic yourself", "approves or rejects"):
        assert phrase in text
