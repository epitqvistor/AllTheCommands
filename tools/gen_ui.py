"""Writes the window's .ui files, one set per window width (src/Client/Ui/WindowLayout.cs has the same widths).

    python tools/gen_ui.py

Stock 3.29 controls only, unique sibling ids, no max_length on TextBox (3.29 rejects it), no margin on a Picture inside
a StackLayout. Lists are made at runtime inside the *_host frames. A caption that does not fit its
button wraps onto a second line: allow about 14 units a character plus 24.

The images (SKIN) are the mod's own, drawn by tools/gen_ui_art.py and added to the game's sprite list by mod.json. A
control has an image or a colour behind it, never both. Wells and text boxes stay flat, so text on them reads well.
"""
from pathlib import Path

from gen_ui_art import LINE, LINES

DIR = Path(__file__).resolve().parent.parent / 'client/Metadata/UI/Mods/all-the-commands'
ROW = 36                      # Theme.RowHeight
TALL = 50                     # Theme.TallRowHeight
MOD = 42                      # Theme.ModifierRowHeight
CARD = 28                     # ItemCardFlow.Row
WINDOW_H, TABS_H, TAB_H = 1450, 1298, 1224

# window, source column, preview column, command list, suggestions: the rest of each tab goes to its middle column
LAYOUTS = {'': (2400, 560, 746, 560, 610), 'Compact': (1960, 440, 606, 480, 500)}

# The black-and-red palette (src/Client/Ui/Theme.cs has the runtime half with the same values).
WINDOW = 'argb( 255, 7, 5, 5 )'
WELL = WINDOW
EDGE, EDGE_STRONG = 'rgb( 90, 32, 35 )', 'rgb( 156, 45, 45 )'
ACCENT_BRIGHT = 'rgb( 255, 90, 69 )'
ACCENT_BRIGHT_BG = 'argb( 255, 255, 90, 69 )'
HEADING, CHANGED = 'rgb( 255, 122, 92 )', 'rgb( 255, 211, 107 )'
TEXT, MUTED, FAINT = 'rgb( 255, 246, 238 )', 'rgb( 224, 207, 198 )', 'rgb( 196, 174, 164 )'
BRIGHT = TEXT
# The game's item colours.
UNIQUE, FOULBORN = 'rgb( 230, 135, 60 )', 'rgb( 200, 162, 255 )'
ITEM_EDGE, ITEM_RULE = 'rgb( 168, 87, 47 )', 'argb( 255, 92, 48, 28 )'
# The names the layouts below use.
GOLD, CAPTION, CAPTION2 = HEADING, HEADING, MUTED
WELL_EDGE, BUTTON_EDGE = EDGE, EDGE
SMALL, SMALLSC, NORMAL, NORMALSC, LARGESC = ('Fonts.SmallNormal', 'Fonts.SmallNormalSC', 'Fonts.Normal',
                                             'Fonts.NormalSC', 'Fonts.LargeSC')

BOX_INSET = 6                 # BoxEdge.Inset: a text box's text off its border

SKIN = 'Art/2DArt/UIImages/Mods/all-the-commands/'     # gen_ui_art.py: NAMES

out, ind = [], 0


def w(s=''):
    out.append('\t' * ind + s if s else '')


class block:
    """with block(...): a control with children; block(...).leaf() for one without."""

    def __init__(self, kind, id, x, y, wd, h, *extra, hidden=False):
        global ind
        w()
        w(f'begin {kind}')
        ind += 1
        for line in (f'id = {id};', f'location = {x}, {y};', f'size = {wd}, {h};'):
            w(line)
        if hidden:
            w('visible = false;')
        for line in extra:
            w(line)

    def __enter__(self):
        return self

    def __exit__(self, *_):
        global ind
        ind -= 1
        w('end')

    def leaf(self):
        self.__exit__()


def label(id, x, y, wd, h, text='', font=SMALLSC, colour=CAPTION2, align='MiddleLeft', outline=False, passive=False, hidden=False):
    extra = ['auto_size = false;', f'text_align = {align};', f'font = {font};', f'foreground_colour = {colour};']
    if outline:
        extra.append('outline_colour = rgb( 0, 0, 0 );')
    if passive:
        extra.append('mouse_enabled = false;')
    block('Label', id, x, y, wd, h, *extra, f'text = "{text}";', hidden=hidden).leaf()


def skin(name, how='stretch'):
    """The line that puts one of the mod's images behind a control; only Window and Panel are made to tile."""
    return f'background = "{SKIN}{name}", {how};'


def border(colour):
    """The lines that put a border of one of LINES' colours inside a frame, as the stock escape menu has its own. Images
    and not pixel_border_colour: that line is one unit, which at most resolutions is under a pixel and partly not drawn."""
    name = next(n for n, c in LINES.items() if colour == f'rgb( {c[0]}, {c[1]}, {c[2]} )')
    pieces = ('Corner', 'Across', 'Corner', 'Down', 'Down', 'Corner', 'Across', 'Corner')
    return 'border = normal, ' + ', '.join(f'"{SKIN}Line{name}{piece}"' for piece in pieces) + ';', 'border_position = inside;'


def frame(id, x, y, wd, h, bg=None, edge=None, hidden=False, mouse=None, art=None):
    """bg is a flat colour, art a skin() instead of it."""
    extra = [art] if art else []
    if mouse is not None:
        extra.append(f'mouse_enabled = {mouse};')
    if bg:
        extra.append(f'background_colour = {bg};')
    if edge:
        extra += border(edge)
    return block('Frame', id, x, y, wd, h, *extra, hidden=hidden)


def card(id, x, y, wd, h):
    return frame(id, x, y, wd, h, None, EDGE, art=skin('Panel', 'tile'))


def push(id, x, y, wd, h, bg, hidden=False):
    """A flat button; its border is the {id}_edge frame the caller puts in it."""
    return block('BasicButton', id, x, y, wd, h, 'mouse_enabled = true;', f'background_colour = {bg};', hidden=hidden)


def image_button(id, x, y, wd, h, art, hidden=False):
    """A Button drawn from three images, as in the stock HUD.ui: it lights up under the mouse and sinks when pressed."""
    return block('Button', id, x, y, wd, h, 'mouse_enabled = true;', 'draw_mode = DrawModeStretched;',
                 *(f'{state.lower()}_image = "{SKIN}{art}{state}";' for state in ('Normal', 'Hover', 'Pressed')), hidden=hidden)


# The game's own item sockets and link (art/uiimages1.txt, 3.29.3c): named, never copied.
STOCK_SOCKETS = {'R': 'ItemsSocketRed', 'G': 'ItemsSocketGreen', 'B': 'ItemsSocketBlue', 'W': 'ItemsSocketWhite',
                 'A': 'AbyssSocket', 'D': 'DelveSocket'}
STOCK_LINK = 'ItemsSocketConnection'          # 61 x 24


def stock_button(id, x, y, wd, h, image, hidden=False):
    """A Button drawn from one of the game's own images in every state."""
    return block('Button', id, x, y, wd, h, 'mouse_enabled = true;', 'draw_mode = DrawModeStretched;',
                 *(f'{state}_image = "Art/2DArt/UIImages/InGame/{image}";' for state in ('normal', 'hover', 'pressed')),
                 hidden=hidden)


def button(id, x, y, wd, h, text, primary=False, font=SMALLSC, gems=None, lit=False):
    """lit: with a {id}_highlight the code shows while what it switches is on. gems: how far from the middle a tab's main action has its two gems; by default they are at its edges."""
    edge, colour = (ACCENT_BRIGHT, 'rgb( 255, 255, 255 )') if primary else (BUTTON_EDGE, TEXT)
    with image_button(id, x, y, wd, h, 'Primary' if primary else 'Button'):
        # The images stretch, so they have no border of their own: it would be thicker on a wider button.
        frame(f'{id}_edge', 0, 0, wd, h, None, edge, mouse='false').leaf()
        if lit:
            frame(f'{id}_highlight', 0, 0, wd, h, 'argb( 255, 122, 24, 20 )', ACCENT_BRIGHT, mouse='false').leaf()
        if font == NORMALSC:        # a tab's main action
            for side, gx in (('left', wd // 2 - gems - 20 if gems else 14), ('right', wd // 2 + gems if gems else wd - 34)):
                frame(f'{id}_gem_{side}', gx, (h - 20) // 2, 20, 20, mouse='false', art=skin('ButtonGem')).leaf()
        label(id.replace('_button', '_label'), 0, 0, wd, h, text, font, colour, 'MiddleCentre', passive=True)


def picker(id, prefix, x, y, wd, h, text):
    """A button that opens a list: its value and an arrow."""
    with push(id, x, y, wd, h, WELL):
        frame(f'{id}_edge', 0, 0, wd, h, None, EDGE_STRONG, mouse='false').leaf()
        label(f'{prefix}_value', 10, 0, wd - 44, h, text, NORMAL, BRIGHT, passive=True)
        frame(f'{prefix}_arrow', wd - 30, (h - 20) // 2, 20, 20, mouse='false', art=skin('Arrow')).leaf()


def textbox(id, x, y, wd, h, hidden=False):
    # The box and its border are a frame behind a see-through TextBox, whose own border would be a unit thick. Code that
    # moves or hides a box does the same with its _edge (BoxEdge.Place).
    frame(f'{id}_edge', x, y, wd, h, WELL, EDGE_STRONG, hidden=hidden, mouse='false').leaf()
    none = 'argb( 0, 0, 0, 0 )'
    block('TextBox', id, x + BOX_INSET, y + LINE, wd - 2 * BOX_INSET, h - 2 * LINE, 'font = Fonts[ "TextBox" ].Normal;',
          'caret_colour = Colours.White;', f'foreground_colour = {BRIGHT};', f'background_colour = {none};',
          f'pixel_border_colour = {none};', 'text = "";', hidden=hidden).leaf()


def choice(id, x, y, wd, h=46, hidden=False):    # DropList.Height
    """A drop-down (DropList): the native ComboBox has a brown border and arrow that cannot be recoloured. Its list opens
    in the tab's drop_popup."""
    with frame(id, x, y, wd, h, hidden=hidden):
        picker(f'{id}_button', id, 0, 0, wd, h, '')


def popup(id, x, y, wd, h):
    return frame(id, x, y, wd, h, None, EDGE_STRONG, hidden=True, mouse='true', art=skin('Panel', 'tile'))


def drop_popup():
    """Where every drop-down of the tab opens (DropPopup sizes and places it); one of the root's last children."""
    with popup('drop_popup', 0, 0, 400, ROW + 10):
        for i in range(5):                      # DropFlow.MostColumns
            frame(f'drop_popup_host_{i}', 5, 5, 390, ROW).leaf()


PAGER_BUTTONS = 7  # PagerView's buttons: PageStrip never needs more


def placeholder(id, x, y, wd, h, text):
    """What a text box is for, at its right end; the code hides it when the text gets there (Placeholder.Fits)."""
    label(id, x, y, wd, h, text, SMALLSC, FAINT, 'MiddleRight', passive=True)


def pager(prefix, x, y, wd, h, most=56):
    """A numbered pager over wd units: < and > side by side, then PAGER_BUTTONS page buttons, so a short list leaves no
    gap before the >. PagerView fills it, and centres it where it has a PagerPlace; a page button's _highlight marks the
    current page."""
    gap = 6
    each = min(most, (wd - gap * (PAGER_BUTTONS + 1)) // (PAGER_BUTTONS + 2))
    button(f'{prefix}_prev_button', x, y, each, h, '<')
    for i in range(PAGER_BUTTONS):
        bx = x + (i + 2) * (each + gap)
        with image_button(f'{prefix}_page_{i}_button', bx, y, each, h, 'Button', hidden=True):
            frame(f'{prefix}_page_{i}_edge', 0, 0, each, h, None, EDGE, mouse='false').leaf()
            frame(f'{prefix}_page_{i}_highlight', 0, 0, each, h, None, ACCENT_BRIGHT, hidden=True, mouse='false',
                  art=skin('PrimaryNormal')).leaf()
            label(f'{prefix}_page_{i}_label', 0, 0, each, h, '', SMALL, TEXT, 'MiddleCentre', passive=True)
    button(f'{prefix}_next_button', x + each + gap, y, each, h, '>')
    return (PAGER_BUTTONS + 2) * each + (PAGER_BUTTONS + 1) * gap


def switch(id, x, y, wd, h, options, hidden=False, font=SMALL):
    """2-3 options side by side, one on (SegmentedSwitch). Code spreads the options in use over wd and hides the rest."""
    with frame(id, x, y, wd, h, WELL, EDGE_STRONG, hidden=hidden):
        for i, text in enumerate(options):
            ox, ow = wd * i // len(options), wd * (i + 1) // len(options) - wd * i // len(options)
            with push(f'{id}_{i}_button', ox, 0, ow, h, 'argb( 0, 0, 0, 0 )'):
                frame(f'{id}_{i}_edge', 0, 0, ow, h, None, EDGE_STRONG, mouse='false').leaf()
                frame(f'{id}_{i}_highlight', 0, 0, ow, h, None, ACCENT_BRIGHT, hidden=True, mouse='false',
                      art=skin('PrimaryNormal')).leaf()
                label(f'{id}_{i}_label', 0, 0, ow, h, text, font, MUTED, 'MiddleCentre', passive=True)


SUCCESS_BG, SUCCESS_EDGE, SUCCESS_TEXT = 'argb( 255, 18, 48, 21 )', 'rgb( 63, 138, 58 )', 'rgb( 182, 245, 168 )'
ERROR_BG, ERROR_EDGE, ERROR_TEXT = 'argb( 255, 46, 15, 13 )', 'rgb( 138, 58, 42 )', 'rgb( 255, 179, 163 )'
TITLE_ROOM = 80  # StepBadge.TitleRoom: what a numbered title's badge and gem take from its text


def group_rule(id, x, y, h):
    """A vertical line between groups of a toolbar."""
    frame(id, x, y, LINE, h, 'argb( 255, 90, 32, 35 )', mouse='false').leaf()


def title(id, x, y, wd, text, number, rule=True, ornament=True, h=34):
    """A numbered panel title: its step badge ({id}_badge) and its green twin with a tick ({id}_badge_done), the text,
    and over a list a red line under it; a red gem at the right end where nothing else is."""
    with frame(f'{id}_badge', x, y, h, h, None, ACCENT_BRIGHT, mouse='false', art=skin('PrimaryNormal')):
        label(f'{id}_badge_label', 0, 0, h, h, str(number), NORMAL, 'rgb( 255, 255, 255 )', 'MiddleCentre', passive=True)
    with frame(f'{id}_badge_done', x, y, h, h, SUCCESS_BG, SUCCESS_EDGE, hidden=True, mouse='false'):
        frame(f'{id}_badge_tick', (h - 24) // 2, (h - 24) // 2, 24, 24, mouse='false', art=skin('Tick')).leaf()
    label(id, x + h + 12, y, wd, h, text, NORMALSC, HEADING, outline=True)
    if rule:
        frame(f'{id}_rule', x, y + 38, wd + TITLE_ROOM if ornament else rule, 2, 'argb( 255, 156, 45, 45 )', mouse='false').leaf()
    if ornament:
        frame(f'{id}_ornament', x + wd + TITLE_ROOM - 20, y + h // 2 - 10, 20, 20, mouse='false', art=skin('Ornament')).leaf()


def heading(id, x, y, wd, text, note=None):
    """A title over a solid red line as wide as the column; note is the id of a small text at its right end."""
    label(id, x, y, 190 if note else wd, 34, text, NORMALSC, HEADING, outline=True)
    if note:
        label(note, x + 200, y, wd - 200, 34, '', SMALLSC, MUTED, 'MiddleRight')
    frame(f'{id}_rule', x, y + 38, wd, 2, 'argb( 255, 156, 45, 45 )', mouse='false').leaf()


def result_bar(id, x, y, wd, h=40, font=SMALL):
    """A green (done) and a red (failed) one-line bar in the same place, both hidden (ResultBar)."""
    for suffix, bg, edge, colour, sign in (('_ok', SUCCESS_BG, SUCCESS_EDGE, SUCCESS_TEXT, 'Tick'),
                                           ('_err', ERROR_BG, ERROR_EDGE, ERROR_TEXT, 'Cross')):
        with frame(f'{id}{suffix}', x, y, wd, h, bg, edge, hidden=True, mouse='false'):
            frame(f'{id}{suffix}_sign', 14, (h - 24) // 2, 24, 24, mouse='false', art=skin(sign)).leaf()
            label(f'{id}{suffix}_label', 48, 0, wd - 60, h, '', font, colour, passive=True)      # ResultBar.Inset


def row_of(x, wd, n, gap=8):
    """n equal columns over wd units: their (x, width)s."""
    each = (wd - gap * (n - 1)) // n
    return [(x + i * (each + gap), each) for i in range(n)]


def save(name, about):
    text = f'// All The Commands - {about}\n// Generated by tools/gen_ui.py: edit that, not this file.\n\n<DEFINITIONS>\n'
    (DIR / name).write_bytes((text + '\n'.join(out) + '\n').replace('\n', '\r\n').encode('ascii'))
    out.clear()


def panel(W, suffix):
    """The window: header, tab host, footer; sized by its contents, so the StackLayout's children take no location."""
    inner = W - 36

    def stacked(id, wd, h, *extra):
        global ind
        w()
        w('begin Frame')
        ind += 1
        for line in (f'id = {id};', f'size = {wd}, {h};', *extra):
            w(line)

    def end():
        global ind
        ind -= 1
        w('end')

    global ind
    w()
    w('begin Frame')
    ind += 1
    for line in ('id = all_the_commands_panel;', 'aspect_mode = scaley;', f'size = {W}, {WINDOW_H};',
                 f'min_size = {W}, {WINDOW_H};', 'auto_size = false, true;', 'float = centre;', 'y = 40;', 'visible = true;',
                 'mouse_enabled = true;', 'propagate_properties = false;', skin('Window', 'tile'), 'border = normal,',
                 *('\t' + ', '.join(f'"{SKIN}Border{piece}"' for piece in row) + end for row, end in (
                     (('TopLeft', 'Top', 'TopRight'), ','), (('Left', 'Right'), ','),
                     (('BottomLeft', 'Bottom', 'BottomRight'), ';'))),
                 'border_position = outside;'):      # inside would cover the tabs' edge
        w(line)
    w()
    w('begin StackLayout')
    ind += 1
    for line in ('id = body;', 'auto_size = true, true;', 'margin = 18, 12, 18, 12;', 'float = centre;'):
        w(line)
    stacked('header_bar', inner, 66)
    label('title_label', 4, 2, 760, 36, 'All The Commands', LARGESC, GOLD, outline=True)
    label('subtitle_label', 6, 38, 760, 22, 'LocalExile Extension  -  powered by LECE', colour=MUTED)
    label('lists_caption', inner - 42 - 20 - 220 - 100, 10, 88, 40, 'Lists', SMALLSC, MUTED, 'MiddleRight')
    switch('lists_switch', inner - 42 - 20 - 220, 10, 220, 40, ('Pages', 'Scroll'))      # MainWindow.ListSwitch
    image_button('close_button', inner - 42, 10, 40, 40, 'Close').leaf()
    end()
    stacked('header_divider', inner - 20, 4, 'float = centre;', skin('Rule'), 'margin = 0, 4, 0, 12;')
    end()
    # Our own tabs (TabStrip has the same sizes): the game's TabContainer draws them in bronze and cannot be recoloured.
    stacked('tabs_host', inner, TABS_H)
    for i in range(10):                         # TabStrip.Most; code sizes and places those in use
        with image_button(f'tab_{i}_button', 11 + i * (inner - 22) // 10, 0, 180, 46, 'Button', hidden=True):
            frame(f'tab_{i}_edge', 0, 0, 180, 46, None, EDGE, mouse='false').leaf()
            frame(f'tab_{i}_highlight', 0, 0, 180, 46, None, ACCENT_BRIGHT, hidden=True, mouse='false', art=skin('PrimaryNormal')).leaf()
            label(f'tab_{i}_label', 0, 0, 180, 46, '', NORMALSC, MUTED, 'MiddleCentre', passive=True)
    frame('tabs_line', 11, 50, inner - 22, 2, 'argb( 255, 156, 45, 45 )', mouse='false').leaf()
    for i in range(10):
        frame(f'tab_page_{i}', 11, 60, inner - 22, TABS_H - 60, hidden=True).leaf()
    end()
    stacked('footer_bar', inner, 34, 'margin = 0, 8, 0, 0;')
    status = inner - 600
    label('status_label', 4, 0, status, 34, 'Connecting to the server...', SMALL, MUTED)
    label('author_label', status + 10, 0, 276, 34, 'Author: epitqvist', colour=CAPTION2, align='MiddleCentre')
    label('hotkey_hint_label', inner - 304, 0, 300, 34, 'F8 - show or hide', colour=MUTED, align='MiddleRight')
    end()
    end()
    w()
    w("// The window's own hover tooltip (PanelTooltip.cs), last so it draws over the tabs. Code sizes, moves and fills it;")
    w('// it never takes the mouse, or hovering it would hide it.')
    with frame('atc_tooltip', 0, 0, 720, 60, None, EDGE_STRONG, hidden=True, mouse='false', art=skin('Panel', 'tile')):
        label('tooltip_title', 12, 12, 696, 34, '', NORMALSC, GOLD, passive=True)
        for i in range(24):
            label(f'tooltip_line_{i}', 12, 46 + 26 * i, 696, 26, '', SMALL, TEXT, passive=True, hidden=True)
    end()
    save(f'Panel{suffix}.ui', 'main window chrome (header, tab host, status bar). Tabs are made at runtime inside tabs_host.')


def tab_root(id, wd):
    return block('Frame', id, 6, 6, wd, TAB_H, 'mouse_enabled = true;', 'propagate_properties = false;')


def gm_tab(W, LW, SW, suffix):
    """Drawn after the approved mockup. What the chosen command shows (from params_caption to the result bar) is moved
    into place by the code: DetailFlow has the same heights."""
    R = W - 70
    TOP, H = 106, TAB_H - 106                           # DetailFlow.PanelHeight
    with tab_root('gm_tab_root', R):
        with card('toolbar', 0, 0, R, 88):
            label('search_caption', 18, 20, 104, 48, 'Search', NORMALSC, MUTED)
            textbox('search_box', 126, 20, 488, 48)       # GmCommandsTab.SearchWidth
            placeholder('search_placeholder', 350, 20, 250, 48, 'name or /command')
            button('clear_search_button', 624, 20, 120, 48, 'Clear', font=SMALLSC)
            group_rule('toolbar_rule', 762, 18, 52)
            label('category_caption', 780, 20, 134, 48, 'Category', NORMALSC, MUTED)
            picker('category_button', 'category', 920, 20, 424, 48, 'All categories')
            label('result_count_label', R - 518, 20, 500, 48, '', NORMALSC, MUTED, 'MiddleRight')
        with card('list_panel', 0, TOP, LW, H):
            heading('list_title', 24, 24, LW - 48, 'Commands')
            frame('list_ornament', LW - 44, 31, 20, 20, mouse='false', art=skin('Ornament')).leaf()
            frame('list_host', 24, 76, LW - 40, 19 * TALL).leaf()       # GmCommandsTab.ListRows
            pager('cmd', 24, H - 68, LW - 48, 44, 56)                   # WindowLayout.CommandPager
        D = R - LW - SW - 36
        with card('detail_panel', LW + 18, TOP, D, H):
            I = D - 48                                  # WindowLayout.DetailWidth
            N = 280 if W > 1960 else 270                # WindowLayout.ParamLabelWidth
            C = I - N                                   # WindowLayout.ParamWidth
            frame('category_chip', 24, 24, 200, 30, None, EDGE_STRONG, hidden=True, mouse='false').leaf()
            label('detail_category', 24, 24, 200, 30, colour=HEADING, align='MiddleCentre')
            # Puts the open command in Quick access, or takes it out (QuickAccess).
            button('quick_toggle_button', 24 + I - 340, 16, 340, 42, 'Add to Quick access')
            label('detail_title', 24, 62, I, 50, 'Choose a command', LARGESC, HEADING, outline=True)
            # Coloured pieces (PieceLine): the code lays out what it uses, left to right.
            with frame('usage_well', 24, 120, I, 56, WELL, EDGE):
                for k in range(12):
                    label(f'usage_part_{k}', 16, 0, 40, 56, '', NORMAL, TEXT, hidden=True)
            for i in range(3):               # CommandDetailView.DescriptionLines
                label(f'desc_line_{i}', 24, 190 + 32 * i, I, 32, '', NORMAL, TEXT)
            heading('params_caption', 24, 234, I, 'Parameters')
            for i in range(6):
                with frame(f'param_row_{i}', 24, 290 + 78 * i, I, 64):
                    label(f'param_label_{i}', 0, 2, N - 20, 32, 'Parameter', NORMALSC, TEXT)
                    label(f'param_required_{i}', 0, 2, 20, 32, '*', NORMALSC, ACCENT_BRIGHT, hidden=True)
                    label(f'param_hint_{i}', 0, 34, N - 20, 26, '', SMALLSC, FAINT)
                    textbox(f'param_input_{i}', N, 8, C, 48)
                    placeholder(f'param_placeholder_{i}', N + C - 314, 8, 300, 48, 'pick from suggestions')
                    choice(f'param_choice_host_{i}', N, 10, C, 44, hidden=True)
                    switch(f'param_switch_{i}', N, 8, C, 48, ('', '', ''), hidden=True, font=SMALLSC)
            # Under the first parameter: only commands with a single one have rolls or a long-text preview.
            label('rolls_caption', 24, 356, I, 26, colour=CAPTION)
            one = I - 96                # CommandDetailView.RollOneBoxLabelWidth
            for i in range(10):
                with frame(f'roll_row_{i}', 24, 390 + 40 * i, I, 36, hidden=True):
                    label(f'roll_label_{i}', 0, 0, one, 36, '', SMALL, TEXT)
                    label(f'roll_full_{i}', 0, 0, I, 36, '', SMALL, MUTED, hidden=True)
                    with push(f'roll_pick_{i}', 0, 0, one, 36, WELL, hidden=True):
                        frame(f'roll_pick_edge_{i}', 0, 0, one, 36, None, BUTTON_EDGE, mouse='false').leaf()
                        label(f'roll_pick_text_{i}', 8, 0, one - 34, 36, '', SMALL, BRIGHT, passive=True)
                        label(f'roll_pick_arrow_{i}', one - 26, 0, 22, 36, '>', align='MiddleCentre', colour=GOLD, passive=True)
                    textbox(f'roll_value_{i}_0', I - 184, 0, 90, 36, hidden=True)
                    textbox(f'roll_value_{i}_1', I - 90, 0, 90, 36, hidden=True)
            for i in range(5):
                label(f'warning_line_{i}', 24, 590 + 28 * i, I, 28, '', SMALL, CHANGED)
            heading('preview_caption', 24, 608, I, 'Preview', 'preview_count')
            with frame('line_well', 24, 664, I, 56, WELL, EDGE):
                for k in range(8):
                    label(f'line_part_{k}', 16, 0, 40, 56, '', NORMAL, TEXT, hidden=True)
            # In the line's place for a parameter too long for one line (an item's JSON): all of it, wrapped.
            with frame('preview_panel', 24, 448, I, 450, WELL, EDGE, hidden=True):
                for i in range(17):
                    label(f'preview_line_{i}', 8, 4 + 26 * i, I - 16, 26, '', SMALL, TEXT)
            label('result_label', 24, 720, I, 56, '', NORMAL, MUTED)
            result_bar('result_bar', 24, 720, I, 56, NORMAL)
            # What the server answered, from the result down to Execute (DetailFlow.Replies).
            heading('replies_title', 24, 242, I, 'Server replies')
            with frame('replies_well', 24, 298, I, 796, WELL, EDGE):
                for i in range(24):             # DetailFlow.ReplyLines
                    label(f'reply_line_{i}', 16, 12 + 32 * i, I - 32, 32, '', NORMAL, FAINT, hidden=True)
            button('execute_button', 24 + I - 342, H - 104, 342, 80, 'Execute', True, NORMALSC, gems=76)
        # One of the two is shown: the suggestions of a lookup parameter, else the quick list.
        with card('suggestions_card', R - SW, TOP, SW, H):
            heading('suggestions_title', 24, 24, SW - 48, 'Suggestions', 'suggestions_caption')
            textbox('suggestions_search', 24, 78, SW - 48, 48)
            placeholder('suggestions_placeholder', SW - 24 - 114, 78, 100, 48, 'search')
            label('suggestions_hint', 24, 134, SW - 48, 44, '', SMALL, MUTED)
            choice('suggestions_source_host', 24, 134, SW - 48, 44, hidden=True)
            choice('suggestions_filter_host', 24, 134, SW - 48, 44, hidden=True)
            frame('suggestions_host', 24, 188, SW - 40, 16 * TALL).leaf()  # CommandDetailView.SuggestionRows
            pager('sugg', 24, H - 68, SW - 48, 44, 56)                  # WindowLayout.SuggestionPager
        with card('quick_card', R - SW, TOP, SW, H):
            heading('quick_title', 24, 24, SW - 48, 'Quick access')
            frame('quick_host', 24, 76, SW - 40, 19 * TALL).leaf()      # CommandDetailView.QuickListRows
            for i, text in enumerate(('Your own list of commands.', 'Open a command and click', 'Add to Quick access.')):
                label(f'quick_empty_{i}', 24, 96 + 36 * i, SW - 48, 36, text, NORMAL, MUTED)
        # Tall enough for every category and the root's last child, so it draws over the panels below it.
        with popup('category_popup', 920, 70, 424, 19 * ROW + 10):
            frame('category_popup_host', 0, 5, 424, 19 * ROW).leaf()
        drop_popup()
    save(f'GmCommandsTab{suffix}.ui', 'GM Commands tab layout.')


def item_tab(W, S, P, suffix):
    """Drawn after the approved mockup, as gm_tab: a toolbar and three columns 18 apart."""
    R = W - 70
    M = R - S - P - 36
    TOP, H = 106, TAB_H - 106                           # WindowLayout.PanelHeight
    wide = W > 1960
    with tab_root('fb_tab_root', R):
        with card('toolbar', 0, 0, R, 88):
            # Free mode: any modifier on any item, any number of them, any value (the server skips the rules).
            label('free_caption', 18, 20, 70, 48, 'Free')
            free = 200 if wide else 140                 # WindowLayout.FreeSwitch
            switch('free_switch', 92, 20, free, 48, ('Off', 'On'), font=SMALLSC)
            x = 92 + free + 18
            group_rule('toolbar_rule_0', x, 18, 52)
            label('preset_caption', x + 18, 20, 98, 48, 'Preset')
            x += 120
            host, name = (380, 498) if wide else (250, 248)     # WindowLayout.PresetList, PresetName
            choice('preset_host', x, 21, host)
            x += host + 8
            textbox('preset_name_box', x, 20, name, 48)
            placeholder('preset_name_placeholder', x + name - 184, 20, 170, 48, 'preset name')
            x += name + 10
            for id, text, wd in (('save', 'Save', 100), ('load', 'Load', 100), ('delete', 'Delete', 120), ('copy', 'Copy', 100)):
                button(f'preset_{id}_button', x, 20, wd, 48, text)
                x += wd + 6
            group_rule('toolbar_rule_1', x + 6, 18, 52)
            # Item codes: Import puts the clipboard's code(s) on the item or into the inventory, Export copies the item as
            # a code, Edit loads the item held on the cursor (Generate then replaces it).
            label('code_caption', R - 516, 20, 132, 48, 'Item code')
            button('code_import_button', R - 380, 20, 126, 48, 'Import')
            button('code_export_button', R - 248, 20, 126, 48, 'Export')
            button('code_held_button', R - 116, 20, 98, 48, 'Edit')
        with card('source_panel', 0, TOP, S, H):
            I = S - 48                                  # WindowLayout.SourceWidth
            title('source_title', 24, 24, I - TITLE_ROOM, 'Choose a unique', 1)
            switch('mode_switch', 24, 78, I, 48, ('Unique items', 'Item bases'), font=SMALLSC)
            textbox('source_search_box', 24, 134, I - 118, 48)
            placeholder('source_search_placeholder', 24 + I - 118 - 114, 134, 100, 48, 'search')
            button('source_clear_button', S - 134, 134, 110, 48, 'Clear')
            # A native ComboBox drops down only a few rows, so this button opens class_popup instead.
            picker('source_class_button', 'source_class', 24, 190, I, 48, 'All item classes')
            button('source_toggle_button', 24, 246, 250, 48, 'Foulborn: only', lit=True)
            label('source_count_label', 282, 246, S - 306, 48, '', NORMAL, MUTED, 'MiddleRight')
            frame('source_list_host', 24, 306, S - 40, 14 * TALL).leaf()    # SourceSelector.PageSize
            pager('source', 24, H - 68, I, 44)                              # WindowLayout.SourcePager
        I = M - 48                                      # WindowLayout.ModifierWidth
        (lx, half), (rx, _) = row_of(24, I, 2)          # half: WindowLayout.FilterWidth
        with card('browser_panel', S + 18, TOP, M, 602):
            title('browser_title', 24, 24, 204, 'Add modifiers', 2, rule=I, ornament=False)
            label('browser_hint', 276, 24, I - 252, 34, '', SMALLSC, MUTED, 'MiddleRight')
            choice('pool_host', lx, 76, half)
            choice('side_host', rx, 76, half)
            choice('tag_host', lx, 128, half)
            textbox('browser_search_box', rx, 128, half, 46)
            placeholder('browser_search_placeholder', rx + half - 114, 128, 100, 46, 'search')
            frame('browser_list_host', 24, 186, I + 8, 8 * MOD).leaf()      # AffixBrowser.PageSize
            pager('browser', 24, 534, I - 268, 44)                          # WindowLayout.BrowserPager
            button('browser_add_button', 24 + I - 250, 532, 250, 48, 'Add to item', True)
        with card('editor_panel', S + 18, TOP + 620, M, 498):               # SlotRow.PanelHeight
            title('editor_title', 24, 24, 300, 'Edit modifiers', 3, rule=False, ornament=False)
            for id, text, wd, off in (('allmax', 'Max all', 122, 374), ('allrand', 'Roll all', 132, 246), ('clear', 'Clear', 108, 108)):
                button(f'editor_{id}_button', 24 + I - off, 18, wd, 46, text)
            # Slot counters (SlotRow lays them out): a caption and a box per slot, filled while used.
            for k, group in enumerate(('p', 's', 'f', 'm')):
                label(f'slots_{group}_caption', 24, 78, 150, 28, hidden=True)
                for b in range(6):                      # SlotRow.MostBoxes
                    frame(f'slot_{group}_{b}', 180 + 24 * b, 82, 20, 20, WELL, EDGE_STRONG, hidden=True, mouse='false').leaf()
                    frame(f'slot_{group}_{b}_on', 180 + 24 * b, 82, 20, 20, ACCENT_BRIGHT_BG, ACCENT_BRIGHT, hidden=True, mouse='false').leaf()
            frame('editor_list_host', 24, 112, I + 8, 5 * MOD).leaf()       # SelectedAffixEditor.Rows
            label('editor_name_label', 24, 326, I - 330, 34, 'Choose an item first', SMALL, MUTED)
            label('editor_range_label', 24 + I - 320, 326, 320, 34, '', SMALL, MUTED, 'MiddleRight')
            textbox('editor_values_box', 24, 364, I - 422, 48)
            placeholder('editor_values_placeholder', 24 + I - 422 - 104, 364, 90, 48, 'value')
            for i, (id, text) in enumerate((('min', 'Min'), ('max', 'Max'), ('random', 'Roll'))):
                button(f'editor_{id}_button', 24 + I - 414 + 104 * i, 364, 98, 48, text)
            button('editor_set_button', 24 + I - 102, 364, 102, 48, 'Set', True)
            for (x, wd), id, text in zip(row_of(24, I, 4), ('remove', 'fracture', 'empower', 'info'),
                                         ('Remove', 'Fracture', 'Empower', 'Details')):
                button(f'editor_{id}_button', x, 424, wd, 48, text)
        # The Crucible view: in the place of the two panels above while view_switch is on it.
        with frame('crucible_panel', S + 18, TOP, M, H, None, EDGE, hidden=True, art=skin('Panel', 'tile')):
            label('crucible_title', 24, 24, 300, 34, 'Crucible modifiers', NORMALSC, HEADING, outline=True)
            frame('crucible_title_rule', 24, 62, I, 2, 'argb( 255, 156, 45, 45 )', mouse='false').leaf()
            frame('crucible_slots_host', 24, 76, I + 8, 5 * MOD).leaf()     # CrucibleItems.Slots
            textbox('crucible_search_box', 24, 302, I - 178, 46)
            placeholder('crucible_search_placeholder', 24 + I - 178 - 114, 302, 100, 46, 'search')
            button('crucible_empty_button', 24 + I - 170, 301, 170, 48, 'Empty slot')
            label('crucible_hint', 24, 354, I, 32, '', SMALLSC, MUTED)
            frame('crucible_list_host', 24, 392, I + 8, 15 * MOD).leaf()    # CrucibleView.PageSize
            pager('crucible', 24, H - 68, I, 44)                            # WindowLayout.CruciblePager
        switch('view_switch', S + 18 + 24 + I - 320, TOP + 16, 320, 40, ('Modifiers', 'Crucible 0/5'), hidden=True, font=SMALLSC)
        with card('preview_panel', R - P, TOP, P, H):
            I = P - 48                                  # WindowLayout.PreviewWidth
            title('preview_title', 24, 24, I - TITLE_ROOM, 'Preview', 4)
            # The item's inventory art (ItemArtView), shrunk to fit, and right of it the item as its tooltip shows it. The
            # card is as tall as the item: ItemCardFlow sizes and places preview_card, its rows and custom_group.
            A = 150 if wide else 110                    # ItemCardFlow.ArtWidth
            C = I - A - 18                              # WindowLayout.CardWidth
            cx = 24 + A + 18
            frame('preview_art_well', 24, 76, A, 300, WELL, ITEM_EDGE, mouse='false').leaf()
            frame('preview_art_host', 28, 80, A - 8, 292, hidden=True).leaf()
            frame('preview_card', cx, 76, C, 200, WELL, ITEM_EDGE, mouse='false').leaf()
            with frame('preview_header', cx, 76, C, 84, None, ITEM_EDGE, art=skin('PreviewHeader')):
                label('preview_name', 8, 6, C - 16, 42, '', LARGESC, UNIQUE, 'MiddleCentre', outline=True)
                label('preview_base', 8, 46, C - 16, 32, '', NORMALSC, UNIQUE, 'MiddleCentre')
            for i in range(4):                          # "Item Level:" "86" "Quality:" "+20%": one colour a label
                label(f'preview_prop_{i}', cx + 4 + i * 60, 164, 60, 34, '', SMALL, TEXT, hidden=True)
            frame('preview_props_rule', cx + 44, 198, C - 88, LINE, ITEM_RULE, hidden=True, mouse='false').leaf()
            frame('preview_list_host', cx + 4, 208, C - 8, 32).leaf()
            with frame('custom_group', 24, 386, I, 78):
                label('custom_caption', 0, 0, I, 28, 'Turn Free on to type and change modifiers', SMALL, MUTED)
                textbox('custom_box', 0, 32, I - 200, 46)
                button('custom_add_button', I - 192, 32, 92, 46, 'Add')
                button('custom_paste_button', I - 92, 32, 92, 46, 'Paste')
            (lx, half), (rx, _) = row_of(0, I, 2)
            with frame('props_group', 24, 732, I, 150):     # ItemCardFlow.PropertiesTop
                label('props_caption', 0, 0, I, 30, 'Item properties', colour=HEADING)
                frame('props_rule', 0, 34, I, 2, 'argb( 255, 90, 32, 35 )', mouse='false').leaf()
                label('ilvl_caption', 0, 48, 146, 46, 'Item level')
                textbox('ilvl_box', 150, 48, 90, 46)
                label('quality_caption', 256, 48, 112, 46, 'Quality')
                textbox('quality_box', 372, 48, 80, 46)
                button('apply_props_button', 462, 48, I - 462, 46, 'Apply')
                # Rarity (base items) and the Volatile Vaal Orb (uniques) share a place: only one of them is shown.
                choice('rarity_host', lx, 104, half)
                button('volatile_button', lx, 104, half, 46, 'Volatile: off')
                button('corrupt_button', rx, 104, half, 46, 'Corrupted: no')
            # Free mode only: the item's Vestigial, Foulborn and Mirrored flags, set by hand; props_group moves up for them.
            # Uneven, as their captions are: 168, 200 and 174 in the compact window, "Foulborn: auto" the widest.
            VW, FW = (I - 16) * 168 // 542, (I - 16) * 200 // 542
            MW = I - 16 - VW - FW
            button('vestigial_button', 24, 848, VW, 46, 'Vestigial: no')
            button('foulborn_button', 24 + VW + 8, 848, FW, 46, 'Foulborn: auto')
            button('mirrored_button', 24 + VW + FW + 16, 848, MW, 46, 'Mirrored: no')
            # The sockets are free mode's too (SocketPicker opens socket_popup): the last column, empty without it. Their
            # caption is cut to fit (its tooltip has all of it).
            (tx, third), (ux, _), (sx, _) = row_of(24, I, 3)
            button('reset_button', tx, 902, third, 46, 'Reset')
            button('preview_refresh_button', ux, 902, third, 46, 'Refresh')
            button('sockets_button', sx, 902, third, 46, 'Sockets')
            label('preview_status', 24, 962, I, 48, '', SMALL, MUTED)
            result_bar('generate_result', 24, 962, I, 48)
            button('generate_button', 24, 1022, I, 72, 'Generate item', True, NORMALSC, gems=130)
        # Every item class at once, in four columns; the root's last child, so it draws over the panels. The code sizes
        # it to the rows it shows.
        with popup('class_popup', 24, TOP + 242, 1210, 16 * ROW + 10):
            for i in range(4):
                frame(f'class_popup_host_{i}', 5 + i * 300, 5, 300, 16 * ROW).leaf()
        # Free mode's socket editor (SocketPicker): over the preview column, its bottom just above the flags, over sockets_button. A click
        # on a socket changes its colour, one between two links them; the box takes the layout as text.
        # Each socket is seven orbs on top of each other (the game's own item sockets, and gen_ui_art.py's SocketE for the
        # next free one), the code shows the one of its colour, with its letter under it. Each gap has the game's link
        # (overlapping both sockets, as on an item) or gen_ui_art.py's LinkOff dot; they come after every orb, so on top.
        PI = P - 48
        SH = 314
        ORB, GAP = 54, 24
        LW, LH = 50, 20                                  # the link's own shape, 61 x 24
        with popup('socket_popup', R - P + 24, TOP + 848 - SH - 8, PI, SH):
            label('socket_caption', 10, 8, PI - 20, 28, 'Click a socket to change its colour', SMALL, MUTED, align='MiddleCentre')
            label('socket_caption_links', 10, 36, PI - 20, 28, 'Click the gap between two to link them', SMALL, MUTED,
                  align='MiddleCentre')
            x0 = (PI - 6 * ORB - 5 * GAP) // 2
            for i in range(6):                          # SocketEditor.Most
                x = x0 + i * (ORB + GAP)
                for colour in 'RGBWAD':
                    stock_button(f'socket_{i}_{colour}_button', x, 70, ORB, ORB, STOCK_SOCKETS[colour], hidden=True).leaf()
                image_button(f'socket_{i}_E_button', x, 70, ORB, ORB, 'SocketE', hidden=True).leaf()
                label(f'socket_{i}_letter', x, 126, ORB, 28, '', SMALL, MUTED, align='MiddleCentre', passive=True)
            for i in range(5):
                mid = x0 + i * (ORB + GAP) + ORB + GAP // 2
                stock_button(f'link_{i}_on_button', mid - LW // 2, 70 + (ORB - LH) // 2, LW, LH, STOCK_LINK, hidden=True).leaf()
                image_button(f'link_{i}_off_button', mid - GAP // 2, 83, GAP, 28, 'LinkOff', hidden=True).leaf()
            textbox('socket_text_box', 10, 166, PI - 168, 46)
            button('socket_use_button', PI - 150, 166, 140, 46, 'Use text')
            (bx, bw), (cx2, cw) = row_of(10, PI - 20, 2)
            button('socket_base_button', bx, 220, bw, 46, 'Base default')
            button('socket_close_button', cx2, 220, cw, 46, 'Close')
            label('socket_error', 10, 274, PI - 20, 32, '', SMALL, ERROR_TEXT)
        drop_popup()
    save(f'FoulbornTab{suffix}.ui', 'Item Creator tab layout.')


def list_row(name, font):
    with block('Frame', 'row_root', 0, 0, 400, ROW, 'propagate_properties = false;'):
        with block('BasicButton', 'row_button', 0, 0, 400, ROW, 'mouse_enabled = true;', 'background_colour = argb( 0, 0, 0, 0 );'):
            frame('row_stripe', 0, 0, 400, ROW, 'argb( 255, 20, 11, 11 )', hidden=True, mouse='false').leaf()
            with frame('row_highlight', 0, 1, 400, ROW - 2, None, ACCENT_BRIGHT, hidden=True, mouse='false', art=skin('RowSelected')):
                frame('row_bar', 0, 0, 4, ROW - 2, 'argb( 255, 255, 90, 69 )', mouse='false').leaf()
            label('row_label', 8, 0, 390, ROW, '', font, TEXT, passive=True)
            label('row_note', 190, 0, 200, ROW, '', font, FAINT, 'MiddleRight', passive=True)  # ScrollingList.NoteWidth
    save(name, "one row of a ScrollingList, loaded once per row into the row's own frame (a Label made in code has no font\n"
         "// and draws nothing). row_button takes the click; it is not the root, which is merged into the window, so code could not find it.")


def tall_row():
    """A row of the GM Commands lists: thin lines between the rows, a category's heading in small caps, an item's icon."""
    with block('Frame', 'row_root', 0, 0, 400, TALL, 'propagate_properties = false;'):
        with block('BasicButton', 'row_button', 0, 0, 400, TALL, 'mouse_enabled = true;', 'background_colour = argb( 0, 0, 0, 0 );'):
            frame('row_line', 0, TALL - LINE, 400, LINE, 'argb( 255, 58, 24, 27 )', mouse='false').leaf()
            frame('row_header_line', 0, TALL - 2, 400, 2, 'argb( 255, 90, 32, 35 )', hidden=True, mouse='false').leaf()
            with frame('row_highlight', 0, 0, 400, TALL - LINE, 'argb( 255, 122, 24, 20 )', hidden=True, mouse='false'):
                frame('row_bar', 0, 0, 5, TALL - LINE, 'argb( 255, 255, 90, 69 )', mouse='false').leaf()
            frame('row_icon', 16, 7, 36, 36, 'argb( 255, 42, 26, 16 )', 'rgb( 90, 58, 26 )', hidden=True, mouse='false').leaf()
            label('row_label', 16, 0, 380, TALL, '', NORMAL, TEXT, passive=True)
            label('row_header', 16, 10, 380, TALL - 12, '', SMALLSC, HEADING, passive=True, hidden=True)
            label('row_note', 200, 0, 190, TALL, '', SMALL, FAINT, 'MiddleRight', passive=True)
    save('ListRowTall.ui', 'one row of a tall ScrollingList (see ListRow.ui).')


def modifier_row():
    """A row of the Item Creator's modifier lists: the modifier and its range."""
    with block('Frame', 'row_root', 0, 0, 400, MOD, 'propagate_properties = false;'):
        with block('BasicButton', 'row_button', 0, 0, 400, MOD, 'mouse_enabled = true;', 'background_colour = argb( 0, 0, 0, 0 );'):
            frame('row_line', 0, MOD - LINE, 400, LINE, 'argb( 255, 58, 24, 27 )', mouse='false').leaf()
            with frame('row_highlight', 0, 0, 400, MOD - 2, 'argb( 255, 122, 24, 20 )', hidden=True, mouse='false'):
                frame('row_bar', 0, 0, 5, MOD - 2, 'argb( 255, 255, 90, 69 )', mouse='false').leaf()
            label('row_label', 16, 0, 200, MOD, '', NORMAL, TEXT, passive=True)
            label('row_note', 300, 0, 90, MOD, '', SMALL, FAINT, 'MiddleRight', passive=True, hidden=True)
    save('ListRowModifier.ui', 'one modifier in a ScrollingList (see ListRow.ui).')


def card_row():
    """A centred line of the item card, or the rule between two of its parts."""
    with block('Frame', 'row_root', 0, 0, 400, CARD, 'propagate_properties = false;'):
        with block('BasicButton', 'row_button', 0, 0, 400, CARD, 'mouse_enabled = true;', 'background_colour = argb( 0, 0, 0, 0 );'):
            frame('row_rule', 40, CARD // 2 - 1, 320, LINE, ITEM_RULE, hidden=True, mouse='false').leaf()
            label('row_label', 8, 0, 384, CARD, '', SMALL, TEXT, 'MiddleCentre', passive=True)
            label('row_caps', 8, 0, 384, CARD, '', SMALLSC, TEXT, 'MiddleCentre', passive=True, hidden=True)
    save('ListRowCard.ui', 'one line of the item card (see ListRow.ui).')


for suffix, (window, source, preview, commands, side) in LAYOUTS.items():
    panel(window, suffix)
    gm_tab(window, commands, side, suffix)
    item_tab(window, source, preview, suffix)
list_row('ListRow.ui', NORMAL)
list_row('ListRowSmall.ui', SMALL)
tall_row()
modifier_row()
card_row()
