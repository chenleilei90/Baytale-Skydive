"""中文短指令只生成已有动作，测试不操作真实桌面。"""

import asyncio

import pytest

from freefall import instant
from freefall.commands import MAX_TYPE_CHARS, Command, parse_line, quote
from test_instant import NoNetwork, ack, client, send, until


@pytest.mark.parametrize(
    "zh, en",
    [
        ("向下滚动两页", "scroll down 2 pages"),
        ("请向上滚动半页。", "scroll up half a page"),
        ("往下翻 ２ 页", "scroll down 2 pages"),
        ("向上翻十页", "scroll up 10 pages"),
        ("下一页", "page down"),
        ("上一页", "page up"),
        ("向下滚动", "scroll down"),
        ("向上滚动二十一格", "scroll up 21"),
        ("往下滚三十格", "scroll down 30"),
        ("单击", "click"),
        ("点击这里", "click"),
        ("双击", "double click"),
        ("右键点击", "right click"),
        ("放大", "zoom in"),
        ("缩小", "zoom out"),
        ("撤销", "undo"),
        ("下一个标签页", "next tab"),
        ("上一个标签页", "previous tab"),
        ("按下 Ctrl + Shift + T", "press Ctrl+Shift+T"),
        ("按回车键", "press enter"),
        ("按下空格", "press space"),
        ("打开记事本", "open 记事本"),
        ("打开 Notepad", "open Notepad"),
    ],
)
def test_same_actions(zh, en):
    expected = instant.match(en, platform="windows")
    assert expected is not None
    assert instant.match(zh, platform="windows") == expected
    (line,) = instant.plan(expected, 640, 400, (12, 20))
    assert isinstance(parse_line(line, width=640, height=400), Command)


@pytest.mark.parametrize("platform", ["windows", "macos"])
@pytest.mark.parametrize(
    "zh, en",
    [
        ("查找", "find"),
        ("打开查找栏", "find"),
        ("后退", "go back"),
        ("前进", "go forward"),
        ("刷新页面", "reload"),
        ("刷新", "reload"),
        ("新建标签页", "new tab"),
        ("打开新标签页", "new tab"),
    ],
)
def test_browser_scope(zh, en, platform):
    for app in (None, "Outlook", "Code.exe"):
        assert instant.match(zh, platform=platform, app=app) is None
    expected = instant.match(en, platform=platform, app="msedge.exe")
    assert expected is not None
    assert instant.match(zh, platform=platform, app="msedge.exe") == expected


@pytest.mark.parametrize(
    "text",
    [
        "不要向下滚动两页",
        "请别打开记事本",
        "请不要点击",
        "不刷新",
        "别再来一次",
        "点击吗？",
        "点击支付",
        "点击，然后刷新",
        "向下滚动一页再点击",
        "下一页并按回车",
        "打开记事本然后输入你好",
        "打开记事本并保存",
        "打开记事本不要输入",
        "打开设置关闭蓝牙",
        "打开 Notepad and type hello",
        "按下回车并发送",
        "输入“你好”再按回车",
        "输入“甲”然后输入“乙”",
        '输入"甲"再输入"乙"',
        "输入一条回复并发给他",
        "输入“未结束",
        "输入“错配“",
        "输入“”",
        "输入“多\n行”",
        "输入“含\x00控制符”",
        "输入“含\u202e方向控制符”",
        "向下滚动零页",
        "向上滚动十一页",
        "向上滚动两十页",
        "向下滚动三十一格",
        "向下滚动一二页",
        "向上滚动-1页",
    ],
)
def test_ambiguous_or_invalid_requests_are_not_instant(text):
    assert instant.match(text, platform="windows", app="Chrome", last_scroll=(0, 0, 360), now=1) is None


@pytest.mark.parametrize(
    "request_text, body",
    [
        ("输入“  你好，  世界！🙂  ”。", "  你好，  世界！🙂  "),
        ('输入 "别动，先说“你好”，don’t！"', "别动，先说“你好”，don’t！"),
        ("请输入：‘ＡＢＣ　e\u0301 👩‍💻’", "ＡＢＣ　e\u0301 👩‍💻"),
        (r'输入「"路径" C:\示例\文档」', r'"路径" C:\示例\文档'),
        ("输入“不要打开记事本，然后点击！”", "不要打开记事本，然后点击！"),
    ],
)
def test_literal_type_round_trip(request_text, body):
    intent = instant.match(request_text)
    assert intent == instant.Intent("type", text=body)
    lines = instant.plan(intent, 640, 400)
    assert lines == ["type " + quote(body)]
    command = parse_line(lines[0])
    assert isinstance(command, Command) and command.args == {"text": body}


@pytest.mark.parametrize(
    "chord", ["Ctrl+A Delete", "Ctrl+C Ctrl+V", "Ctrl++", "Ctrl+.", "Ctrl+Ctrl+T", "Ctrl + ", "A+B", "Ctrl++T"]
)
def test_reject_incomplete_or_multiple_chords(chord):
    assert instant.match("按下 " + chord) is None


def test_quoted_type_limit_and_smart_quotes():
    body = "字" * MAX_TYPE_CHARS
    assert instant.match(f"输入“{body}”") == instant.Intent("type", text=body)
    assert instant.match(f"输入“{body}多”") is None
    assert parse_line('type "“你好！”"').args["text"] == "“你好！”"
    assert parse_line("type “你好！”").args["text"] == "你好！"


def test_dry_run_preserves_literal_without_a_model(monkeypatch):
    net = NoNetwork(monkeypatch)
    body = "  don’t 改动“原文”　👩‍💻  "

    async def run():
        async with client("dry-run") as (ws, session):
            await send(ws, "input.text.append", text=f"输入「{body}」")
            command = (await until(ws, "computer.commands"))["cmds"][0]
            assert command["mode"] == "dry-run" and command["line"] == "type " + quote(body)
            await ack(ws, command)
            await asyncio.wait_for(session.job, 1)

    asyncio.run(run())
    assert net.calls == []


def test_repeats_need_a_recent_scroll_and_click_needs_a_pointer():
    last = (10.0, 0, -360)
    for zh, en in [("再来一次", "again"), ("再来一点", "a little more")]:
        assert instant.match(zh) is None
        assert instant.match(zh, last_scroll=last, now=25.1) is None
        assert instant.match(zh, last_scroll=last, now=25) == instant.match(en, last_scroll=last, now=25)
    with pytest.raises(instant.InstantError):
        instant.plan(instant.match("点击"), 640, 400)
