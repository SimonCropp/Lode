/*
 * The boundary between Lode's managed side and the renderer for a platform, which on macOS is
 * liblode_ui.dylib, built from native/swift.
 *
 * The managed side lays each window out whole and says what to draw: rectangles, text, symbols,
 * file icons, thumbnails and pictures, each with where it goes, and where the boxes to type in
 * are. The renderer draws them and reports what the user did, in the same coordinates: points,
 * from the top left of the window's content. Nothing here knows what
 * a tab or a file is, so a change to the window is a change to managed code, tested on any
 * platform, and this header changes only when the window needs something drawn that it can't say.
 *
 * There can be several windows. Each is known by the number lode_open_window gave it, which is
 * positive and never given to another, and every event says which it is from.
 *
 * Every function is called on the thread that called lode_init, which must be the process's main
 * thread: AppKit requires it.
 */
#ifndef LODE_H
#define LODE_H

#include <stdint.h>

/* Raised with any change to a struct or a function here. The managed side refuses a library whose
 * version is not the one it was built against, rather than read a struct laid out another way. */
#define LODE_VERSION 5

/* A string in the blob beside it, as UTF-8 with no terminator. Length 0 is no string. */
typedef struct LodeString {
    int32_t offset;
    int32_t length;
} LodeString;

typedef enum LodeItemKind {
    /* The rectangle filled, with corners of radius. */
    LODE_ITEM_FILL = 0,
    /* The rectangle's edge, one point wide, inside it. */
    LODE_ITEM_STROKE = 1,
    /* text, in font, on one line, centred down the rectangle and cut short with an ellipsis
     * where it is wider. */
    LODE_ITEM_TEXT = 2,
    /* The SF Symbol named by text, in color, fitted inside the rectangle. */
    LODE_ITEM_SYMBOL = 3,
    /* The icon Finder shows for the file or folder at the path in text. */
    LODE_ITEM_FILE_ICON = 4,
    /* The picture in the file at the path in text, as big as it is where the rectangle has the
     * room, and otherwise made smaller to fit, its shape kept, in the rectangle's middle. A file
     * that is no picture draws nothing. */
    LODE_ITEM_IMAGE = 5,
    /* What Quick Look shows of the file at the path in text, a picture's own picture say, fitted
     * inside the rectangle with its shape kept. Until that is made, and for a file Quick Look
     * has nothing for, the icon Finder shows for it. Made off the main thread, and the window
     * drawn again once it is. color is no colour here: it is a number the managed side changes
     * when the file does, so its thumbnail is made again. */
    LODE_ITEM_THUMBNAIL = 6
} LodeItemKind;

typedef enum LodeFont {
    LODE_FONT_BODY = 0,
    LODE_FONT_BOLD = 1,
    LODE_FONT_SMALL = 2,
    /* Every character as wide as every other, for code and a diff's lines. */
    LODE_FONT_MONO = 3,
    LODE_FONT_COUNT = 4
} LodeFont;

typedef enum LodeItemFlags {
    LODE_TEXT_CENTER = 1,
    LODE_TEXT_RIGHT = 2,
    /* Cut short in the middle rather than at the end, as a file's name is, so its extension
     * still shows. */
    LODE_TEXT_TRUNCATE_MIDDLE = 4,
    /* Drawn at half strength, as a hidden file's icon is. For LODE_ITEM_FILE_ICON and
     * LODE_ITEM_THUMBNAIL. */
    LODE_ITEM_DIMMED = 8
} LodeItemFlags;

typedef struct LodeItem {
    int32_t kind;
    float x;
    float y;
    float width;
    float height;
    /* 0xAARRGGBB. */
    uint32_t color;
    LodeString text;
    int32_t font;
    int32_t flags;
    float radius;
} LodeItem;

/* A scrollbar, over what the items draw. top, visible and total are in points: how far down
 * what it scrolls starts, how much of it shows, and how much there is. */
typedef struct LodeScroller {
    int32_t id;
    float x;
    float y;
    float width;
    float height;
    int32_t top;
    int32_t visible;
    int32_t total;
} LodeScroller;

typedef enum LodeFieldFlags {
    /* Of several lines: Return starts a new one and the arrows move through them. */
    LODE_FIELD_MULTILINE = 1,
    /* The one the keyboard is in. Acted on when it changes from one screen to the next, so a
     * box the user has clicked into since is not taken from them by a screen laid out before
     * the managed side heard of it. */
    LODE_FIELD_FOCUSED = 2
} LodeFieldFlags;

/* A box to type in, over what the items draw: the platform's own, so the caret, a selection,
 * undo, paste and an input method are the system's. Only its text is the renderer's to draw:
 * the box around it, and what it says while empty, are items like any others.
 *
 * What is typed is the box's own from then on, reported with LODE_EVENT_FIELD_CHANGED. text is
 * put in the box when the box is first listed and whenever revision is not what it was at the
 * screen before: the managed side raises it when it changes the text itself, and not when it
 * hands back what the box reported. */
typedef struct LodeField {
    /* Which box, from one screen to the next. Positive. */
    int32_t id;
    float x;
    float y;
    float width;
    float height;
    LodeString text;
    /* 0xAARRGGBB, of what is typed. */
    uint32_t color;
    int32_t font;
    int32_t flags;
    int32_t revision;
} LodeField;

/* Text shown when the pointer rests in the rectangle. */
typedef struct LodeTip {
    float x;
    float y;
    float width;
    float height;
    LodeString text;
} LodeTip;

typedef struct LodeScreen {
    /* Changes with what is drawn. A screen presented with the generation of the one before is
     * not decoded or drawn again. */
    int32_t generation;
    const uint8_t* strings;
    int32_t strings_length;
    const LodeItem* items;
    int32_t item_count;
    const LodeScroller* scrollers;
    int32_t scroller_count;
    const LodeTip* tips;
    int32_t tip_count;
    LodeString title;
    /* 0xAARRGGBB, behind every item. */
    uint32_t background;
    /* Whether the controls AppKit draws, the scrollbars and menus, are dark. */
    int32_t dark;
    const LodeField* fields;
    int32_t field_count;
    /* The files a drag begun now would carry, as their paths with a zero byte between one and
     * the next: set while the button is down on something that can be dragged, and otherwise
     * empty. With it set, the pointer moved a few points with the button held begins a drag of
     * those files, which Finder or any app can take, and which this window, or another of
     * Lode's, takes as it does one from them. */
    LodeString drag;
    /* What letting go of what is dragged over the window would do where the pointer is, as the
     * managed side made of the last LODE_EVENT_DRAG_OVER: a LodeDrop. */
    int32_t drop;
} LodeScreen;

typedef enum LodeDrop {
    /* Nothing: not somewhere files can go. */
    LODE_DROP_NONE = 0,
    LODE_DROP_COPY = 1,
    LODE_DROP_MOVE = 2
} LodeDrop;

typedef enum LodeEventKind {
    LODE_EVENT_MOUSE_DOWN = 1,
    LODE_EVENT_MOUSE_UP = 2,
    LODE_EVENT_MOUSE_DRAGGED = 3,
    /* The secondary button, or the primary with Control held. */
    LODE_EVENT_RIGHT_DOWN = 4,
    /* id is the key's virtual key code and text what it typed, if anything. */
    LODE_EVENT_KEY = 5,
    /* amount is how far, down positive: in points where precise is set, as a trackpad reports
     * it, otherwise in lines, as a wheel does. */
    LODE_EVENT_WHEEL = 6,
    /* The scrollbar id was moved, to show from value points down. */
    LODE_EVENT_SCROLL_TO = 7,
    /* A menu bar item was picked, or one of the Dock's menu: id is its own. Of no window: it is
     * for whichever is in front. */
    LODE_EVENT_COMMAND = 8,
    /* A window's close button. The managed side decides what it means. */
    LODE_EVENT_CLOSE = 9,
    /* Quit, from the menu or the Dock. */
    LODE_EVENT_QUIT = 10,
    /* What the box id says was changed by the user: text is all of it now. */
    LODE_EVENT_FIELD_CHANGED = 11,
    /* The keyboard went to the box id, by a click in it or because a screen said so. */
    LODE_EVENT_FIELD_FOCUSED = 12,
    /* Files are being dragged over the content, from this window, another of Lode's or another
     * app, and are now at x and y. value is 1 where the drag began in this window. text is their
     * paths, with
     * a zero byte between one and the next, in the first of these a drag reports as it comes
     * over the content, and empty in the rest. Answered by the drop of the next screen. */
    LODE_EVENT_DRAG_OVER = 13,
    /* What was dragged over the content has left it, or the drag was given up. */
    LODE_EVENT_DRAG_LEFT = 14,
    /* Files were let go of at x and y, where the last screen's drop was not LODE_DROP_NONE.
     * text is their paths, with a zero byte between one and the next, and value is 1 where the
     * drag began in this window. */
    LODE_EVENT_DROP = 15,
    /* A drag begun in this window is over, wherever it ended. No LODE_EVENT_MOUSE_UP follows
     * the press that began it. */
    LODE_EVENT_DRAG_ENDED = 16,
    /* The system handed the app something to open: a folder or a file from Finder or dropped on
     * the Dock's icon, a file another app wants shown, or a link of a scheme the app says it
     * opens. text is each, with a zero byte between one and the next: a file or folder as its
     * path, anything else as the link it is. One handed over as the app starts is reported at
     * the first poll. Of no window. */
    LODE_EVENT_OPEN = 17,
    /* amount is how far across, to the right positive, in points or in lines as
     * LODE_EVENT_WHEEL's is. A wheel turned, or two fingers moved, is reported as going the one
     * way: across where it went further across than down, and otherwise down. */
    LODE_EVENT_WHEEL_ACROSS = 18
} LodeEventKind;

/* A key that a box has no use for is reported as LODE_EVENT_KEY, as it is from the content, with
 * no text: Escape and Tab from any box, and from a box of one line Return, with Option too, the
 * up and down arrows, the page keys, Home and End. Every other key is the box's own. */

typedef enum LodeModifiers {
    LODE_MODIFIER_SHIFT = 1,
    LODE_MODIFIER_CONTROL = 2,
    LODE_MODIFIER_OPTION = 4,
    LODE_MODIFIER_COMMAND = 8
} LodeModifiers;

typedef struct LodeEvent {
    int32_t kind;
    /* The window it is from, or 0 for one that is of none: a menu's command, a quit, and what
     * the system handed over to open. */
    int32_t window;
    int32_t id;
    float x;
    float y;
    /* 2 for the second press of a double click. */
    int32_t clicks;
    int32_t modifiers;
    int32_t value;
    float amount;
    int32_t precise;
    LodeString text;
} LodeEvent;

/* Where a window is, in the top left origin coordinates of the primary display. */
typedef struct LodePlacement {
    int32_t x;
    int32_t y;
    int32_t width;
    int32_t height;
    int32_t known;
} LodePlacement;

typedef struct LodeInput {
    /* Whether the system's appearance is dark, for a theme that follows it. */
    int32_t system_dark;
    /* The window in front: the one a menu's command is for, and that takes what the system
     * hands over to open. The one last in front while another app is. 0 with none open. */
    int32_t front;
    /* What happened since the last poll, in every window, oldest first. They and strings stay
     * valid until the next call to lode_poll_input. */
    const LodeEvent* events;
    int32_t event_count;
    const uint8_t* strings;
    int32_t strings_length;
} LodeInput;

/* How a window stands: states, sampled when asked for, rather than events. */
typedef struct LodeWindowState {
    /* The content's size, in points. */
    float width;
    float height;
    /* Where the pointer is, or -1 for both while it is outside the content or the window is not
     * the one in front. */
    float pointer_x;
    float pointer_y;
    int32_t minimized;
    /* Left unknown while the window is minimized or full screen, neither of which is a place to
     * open at next time. */
    LodePlacement placement;
} LodeWindowState;

/* A point of a window's content, as where it is on the screen and what of Lode's is there: what
 * says where something dragged out of one window was let go. */
typedef struct LodeSpot {
    /* On the screen, counted as a LodePlacement's x and y are. */
    int32_t screen_x;
    int32_t screen_y;
    /* The window of Lode's that is front-most there, which may be the one asked of, or 0 where
     * none is, or another app's window is over it. */
    int32_t window;
    /* Where that is in that window's content. */
    float x;
    float y;
} LodeSpot;

/* The ids of menu items the renderer acts on itself, sending whatever has the keyboard the
 * platform's own action. The window's content answers copy, paste, select all, undo and redo
 * with a LODE_EVENT_COMMAND of the same id; a box to type in, in the window or in a prompt,
 * takes them all as it would in any app, so what is undone there is the typing. Every other id
 * is the managed side's own, and must be positive. */
typedef enum LodeStandardCommand {
    LODE_COMMAND_CUT = -1,
    LODE_COMMAND_COPY = -2,
    LODE_COMMAND_PASTE = -3,
    LODE_COMMAND_SELECT_ALL = -4,
    LODE_COMMAND_HIDE = -5,
    LODE_COMMAND_QUIT = -6,
    LODE_COMMAND_MINIMIZE = -7,
    LODE_COMMAND_UNDO = -8,
    LODE_COMMAND_REDO = -9
} LodeStandardCommand;

typedef enum LodeMenuFlags {
    LODE_MENU_SEPARATOR = 1,
    /* Read for a menu shown by lode_popup_menu only. In the menu bar AppKit greys an item
     * nothing would answer, as it does in any app. */
    LODE_MENU_DISABLED = 2,
    LODE_MENU_CHECKED = 4,
    /* The menu of the menu bar that AppKit lists the open windows at the end of. */
    LODE_MENU_WINDOWS = 8
} LodeMenuFlags;

/* One item of a menu, listed parents before children. */
typedef struct LodeMenuItem {
    /* 0 for one that only holds a submenu. */
    int32_t id;
    /* The index of the item whose submenu this is in, or -1 for one at the top: in the menu bar,
     * the menus themselves. */
    int32_t parent;
    int32_t flags;
    LodeString title;
    /* The key that picks it with Command held, and what else is held: LODE_MODIFIER_SHIFT,
     * LODE_MODIFIER_OPTION or LODE_MODIFIER_CONTROL. Read for the menu bar only. */
    LodeString key;
    int32_t key_modifiers;
} LodeMenuItem;

typedef void (*LodeSessionEnd)(void);
typedef void (*LodeResized)(int32_t window, float width, float height);

/* What the calls below are asked for, by number. Declared with the types, and not among the
 * calls, so the renderer, which takes this header for its types alone, has their names too. */
typedef enum LodeClipboard {
    /* The text copied. */
    LODE_CLIPBOARD_TEXT = 0,
    /* The files copied, in Finder say, as their paths with a zero byte between one and the
     * next. Nothing where what was copied is not files. */
    LODE_CLIPBOARD_FILES = 1
} LodeClipboard;

typedef enum LodeChoose {
    /* A folder, which can be made there and then. */
    LODE_CHOOSE_FOLDER = 0,
    /* An app, starting in the Applications folder. */
    LODE_CHOOSE_APP = 1
} LodeChoose;

typedef enum LodeOpens {
    /* The links of a scheme, x-github-client say. */
    LODE_OPENS_LINKS = 0,
    /* Folders: what another app has open one in, and what it shows a file in. */
    LODE_OPENS_FOLDERS = 1
} LodeOpens;

#ifndef LODE_TYPES_ONLY

#ifdef __cplusplus
extern "C" {
#endif

/* LODE_VERSION as the library was built. Callable before lode_init. */
int32_t lode_version(void);

/* Makes the application and its menu bar, with no window yet. The first menu listed is the
 * application's own, which AppKit titles. 1 once it is up. */
int32_t lode_init(
    const LodeMenuItem* menu,
    int32_t menu_count,
    const uint8_t* menu_strings,
    int32_t menu_strings_length);

/* Opens a window, in front of any there are, and shows it: where placement says, if that is
 * known and can still be reached, and otherwise in the middle of the screen with content of the
 * width and height given. Its number, or 0 before lode_init. */
int32_t lode_open_window(int32_t width, int32_t height, const char* title, const LodePlacement* placement);

/* Shuts a window, for good. Nothing is reported of it afterwards, and a call that names it
 * does nothing. */
void lode_close_window(int32_t window);

/* Draws the screen in a window, if its generation is not that of the screen drawn there last.
 * 1 where there is such a window. */
int32_t lode_present(int32_t window, const LodeScreen* screen);

/* Hands waiting events to AppKit and waits out what is left of a frame, returning early once
 * one leaves something for lode_poll_input. Once a turn of the managed side's loop, after each
 * window's screen has been presented. */
void lode_pump(void);

void lode_poll_input(LodeInput* input);

/* 1 where there is such a window, and state was written. */
int32_t lode_window_state(int32_t window, LodeWindowState* state);

/* Where a point of a window's content is: see LodeSpot. 1 where there is such a window. */
int32_t lode_spot(int32_t window, float x, float y, LodeSpot* spot);

/* Called as a window is resized, with which and its content's new size. AppKit follows a drag of
 * a window's edge in a loop of its own, inside lode_pump, so nothing presents a screen for the
 * new size until the drag ends: this is where the managed side lays one out and hands it to
 * lode_draw, so the window is drawn at each size the drag passes through. */
void lode_on_resize(LodeResized resized);

/* Draws the screen in a window, whatever its generation, and returns. For the lode_on_resize
 * callback, and for a window to be seen as it stands behind a menu or a question. */
int32_t lode_draw(int32_t window, const LodeScreen* screen);

/* How wide text is in font, in points, and how tall a line of it. Callable before lode_init. */
float lode_measure(const uint8_t* text, int32_t length, int32_t font);
float lode_line_height(int32_t font);

/* How wide a scrollbar is. Callable before lode_init. */
float lode_scroller_width(void);

/* Shows a menu at a point of a window's content and waits for it. The id picked, or 0 for
 * none. */
int32_t lode_popup_menu(
    int32_t window,
    const LodeMenuItem* items,
    int32_t count,
    const uint8_t* strings,
    int32_t strings_length,
    float x,
    float y);

/* Asks a question and waits for the answer. buttons is their titles, a line each, the first the
 * default. The index of the one pressed. */
int32_t lode_alert(const char* title, const char* message, const char* buttons, int32_t warning);

/* Asks for a line of text and waits for it. The number of bytes written to buffer, as UTF-8 with
 * no terminator, or -1 when cancelled or when it would not fit. */
int32_t lode_prompt(
    const char* title,
    const char* message,
    const char* initial,
    const char* accept,
    uint8_t* buffer,
    int32_t buffer_length);

/* Moves a file or folder to the Trash. -1 when it could not be. Otherwise how many bytes the
 * path it now has there takes, as UTF-8 with no terminator, written to buffer where that fits
 * in buffer_length, so it can be put back: 0 where the system didn't say where it went. */
int32_t lode_trash(const char* path, uint8_t* buffer, int32_t buffer_length);

void lode_set_clipboard(const char* text);

/* Puts files on the clipboard, for Finder or any app to paste, with their paths as text, a line
 * each, for an app that pastes text. paths is each path as UTF-8, with a zero byte between one
 * and the next. */
void lode_set_clipboard_files(const uint8_t* paths, int32_t length);

/* Reads the clipboard. How many bytes what it holds takes, as UTF-8 with no terminator, written
 * to buffer where that fits in buffer_length: a caller told of more than it had room for asks
 * again with a buffer that big. 0 for nothing of the kind asked for. */
int32_t lode_clipboard(int32_t what, uint8_t* buffer, int32_t buffer_length);

/* The apps that can open the file at a path, the one that opens it by default first, as their
 * paths with a zero byte between one and the next. How many bytes they take, written to buffer
 * where that fits in buffer_length, as lode_clipboard writes what it holds. 0 for none. */
int32_t lode_apps_for(const char* path, uint8_t* buffer, int32_t buffer_length);

/* Asks for a folder or an app in the system's own panel, opened at the folder start where one
 * is given, and waits for it. accept is its default button's title. The number of bytes written
 * to buffer, the path picked as UTF-8 with no terminator, or -1 when cancelled or when it would
 * not fit. */
int32_t lode_choose(
    int32_t what,
    const char* title,
    const char* start,
    const char* accept,
    uint8_t* buffer,
    int32_t buffer_length);

/* The app that opens the links of a scheme, or folders, by default, as its path. How many bytes
 * that takes, written to buffer where it fits in buffer_length, as lode_clipboard writes what it
 * holds. 0 for none. scheme is read only for LODE_OPENS_LINKS. */
int32_t lode_default_app(int32_t what, const char* scheme, uint8_t* buffer, int32_t buffer_length);

/* Makes the app at a path what opens the links of a scheme, or folders, by default, for this
 * user, first telling the system of the app as it now is, which is how it learns what the app
 * says it opens. For folders the app is also made the file viewer other apps show a file in,
 * unless it is Finder, which is that with nothing set. 1 where the system took it. */
int32_t lode_set_default_app(int32_t what, const char* scheme, const char* app);

/* Tells the system of the app at a path as it now is: one that no longer says it opens a kind
 * of link is otherwise still handed them. */
void lode_register_app(const char* app);

/* The items the Dock's menu for the app has, above the system's own, in place of any set before.
 * A flat list as lode_popup_menu's. Picking one is reported as a LODE_EVENT_COMMAND of its id. */
void lode_set_dock_menu(
    const LodeMenuItem* items,
    int32_t count,
    const uint8_t* strings,
    int32_t strings_length);

/* Brings a window to the front, restoring it if it is minimized. */
void lode_focus(int32_t window);

/* Draws a screen to a PNG file instead of the window, at one pixel a point. Needs no lode_init,
 * so it can run with nobody logged in. 1 when written. */
int32_t lode_capture(const LodeScreen* screen, int32_t width, int32_t height, const char* png_path);

/* Called at a logout, restart or shutdown, from inside lode_pump, after which the process is
 * ended: the last chance to save. */
void lode_on_session_end(LodeSessionEnd ended);

/* Shuts every window. */
void lode_shutdown(void);

#ifdef __cplusplus
}
#endif

#endif

#endif
