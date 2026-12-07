-- purrTTY kFS: a dark colour scheme for kC and kASM in a purrTTY terminal.
--
-- Every token class of kC gets its own colour: keywords, types, functions, the game's built-in
-- services (x_*, kfs_*), header constants (X_LIGHT_*, THRUSTER_COUNT), the program's own #defines,
-- parameters, members, numbers, strings and the printf conversions inside them, operators and the
-- preprocessor. Covers Vim's syntax groups, tree-sitter captures (@...) and the kFS language
-- server's semantic tokens (@lsp.type.* / @lsp.typemod.*).
--
-- The background is left to the terminal (Normal has no bg), so purrTTY's theme, its opacity and
-- in-world panels show through. `purr nvim` applies it unless the player picked a colour scheme or
-- turned it off (colorscheme = false, or PURRTTY_KFS_COLORSCHEME=0); by hand:
--   :lua dofile(vim.env.PURRTTY_KFS_NVIM .. '/colors/purrtty_kfs.lua')
-- or, with the folder on 'runtimepath', :colorscheme purrtty_kfs.

local p = {
  fg = '#d4d8e8',
  dim = '#8a90a8',
  comment = '#6c7391',
  string = '#9fd28b',
  special = '#89dceb', -- escapes and printf conversions
  number = '#f3a46b',
  keyword = '#c39af0',
  preproc = '#b7a6f5',
  type = '#ecd08c',
  func = '#82aaf5',
  builtin = '#5fd2c7', -- the game's services and library
  macro = '#f2848c', -- the program's own #defines
  const = '#f0a3c4', -- header constants (X_LIGHT_ON, THRUSTER_COUNT)
  param = '#f0c6a0',
  member = '#a8c7fa',
  operator = '#a3b1d6',
  -- UI
  line_nr = '#4c5270',
  cursor_line = '#262838',
  visual = '#39405a',
  float = '#23253a',
  float_sel = '#3b4061',
  border = '#3b4061',
  search = '#5a4a2a',
  status = '#2a2d42',
  status_nc = '#22243a',
}

vim.cmd('highlight clear')
if vim.g.syntax_on then vim.cmd('syntax reset') end
vim.o.background = 'dark'
vim.g.colors_name = 'purrtty_kfs'

local set = vim.api.nvim_set_hl
local function hl(groups, spec)
  if type(groups) == 'string' then groups = { groups } end
  for _, g in ipairs(groups) do set(0, g, spec) end
end
local function link(groups, target)
  if type(groups) == 'string' then groups = { groups } end
  for _, g in ipairs(groups) do set(0, g, { link = target }) end
end

-- ------------------------------------------------------------------ editor
hl('Normal', { fg = p.fg })
hl({ 'NormalNC', 'NormalSB' }, { fg = p.fg })
hl({ 'NormalFloat', 'Pmenu' }, { fg = p.fg, bg = p.float })
hl('FloatBorder', { fg = p.comment, bg = p.float })
hl('FloatTitle', { fg = p.func, bg = p.float, bold = true })
hl('PmenuSel', { fg = p.fg, bg = p.float_sel, bold = true })
hl({ 'PmenuSbar' }, { bg = p.float })
hl('PmenuThumb', { bg = p.float_sel })
hl('CursorLine', { bg = p.cursor_line })
hl('CursorColumn', { bg = p.cursor_line })
hl('ColorColumn', { bg = p.cursor_line })
hl('LineNr', { fg = p.line_nr })
hl('CursorLineNr', { fg = p.keyword, bold = true })
hl({ 'SignColumn', 'FoldColumn' }, { fg = p.line_nr })
hl('Folded', { fg = p.dim, bg = p.cursor_line })
hl('Visual', { bg = p.visual })
hl('Search', { fg = p.fg, bg = p.search })
hl({ 'IncSearch', 'CurSearch' }, { fg = '#1e1f29', bg = p.number, bold = true })
hl('MatchParen', { fg = p.number, bg = p.visual, bold = true })
hl('StatusLine', { fg = p.fg, bg = p.status })
hl('StatusLineNC', { fg = p.comment, bg = p.status_nc })
hl({ 'TabLine', 'TabLineFill' }, { fg = p.comment, bg = p.status_nc })
hl('TabLineSel', { fg = p.fg, bg = p.status, bold = true })
hl({ 'WinSeparator', 'VertSplit' }, { fg = p.border })
hl({ 'NonText', 'EndOfBuffer', 'Whitespace' }, { fg = p.border })
hl('SpecialKey', { fg = p.comment })
hl('Directory', { fg = p.func })
hl('Title', { fg = p.func, bold = true })
hl('ErrorMsg', { fg = p.macro, bold = true })
hl('WarningMsg', { fg = p.type })
hl('MoreMsg', { fg = p.string })
hl('ModeMsg', { fg = p.fg, bold = true })
hl('Question', { fg = p.builtin })
hl('WildMenu', { fg = p.fg, bg = p.float_sel })
hl('QuickFixLine', { bg = p.visual, bold = true })

-- ------------------------------------------------------------------ syntax (Vim groups)
hl('Comment', { fg = p.comment, italic = true })
hl({ 'String', 'Character' }, { fg = p.string })
hl({ 'Number', 'Float' }, { fg = p.number })
hl('Boolean', { fg = p.number, bold = true })
hl('Constant', { fg = p.const })
hl('Identifier', { fg = p.fg })
hl('Function', { fg = p.func })
hl({ 'Statement', 'Keyword', 'Conditional', 'Repeat', 'Label', 'Exception' }, { fg = p.keyword })
hl('Operator', { fg = p.operator })
hl({ 'PreProc', 'Include', 'Define', 'PreCondit' }, { fg = p.preproc })
hl('Macro', { fg = p.macro })
hl({ 'Type', 'Typedef', 'Structure' }, { fg = p.type })
hl('StorageClass', { fg = p.keyword, italic = true })
hl('Special', { fg = p.special })
hl('SpecialChar', { fg = p.special, bold = true })
hl('Delimiter', { fg = p.dim })
hl('Tag', { fg = p.func })
hl('Todo', { fg = p.type, bold = true })
hl('Error', { fg = p.macro, bold = true })
hl('Underlined', { underline = true })

-- ------------------------------------------------------------------ tree-sitter
link('@variable', 'Identifier')
hl('@variable.parameter', { fg = p.param, italic = true })
hl({ '@variable.member', '@property', '@field' }, { fg = p.member })
hl('@variable.builtin', { fg = p.builtin })
hl({ '@constant', '@constant.macro' }, { fg = p.macro })
hl('@constant.builtin', { fg = p.number, bold = true })
link({ '@string' }, 'String')
link('@character', 'Character')
hl({ '@string.escape', '@string.special', '@character.special' }, { fg = p.special, bold = true })
link('@number', 'Number')
link('@number.float', 'Float')
link('@boolean', 'Boolean')
hl('@type', { fg = p.type })
hl('@type.builtin', { fg = p.type, italic = true })
hl('@type.definition', { fg = p.type, bold = true })
hl('@attribute', { fg = p.preproc })
hl('@function', { fg = p.func, bold = true })
hl('@function.call', { fg = p.func })
hl({ '@function.builtin' }, { fg = p.builtin, bold = true })
hl('@function.macro', { fg = p.macro })
hl({ '@keyword', '@keyword.function', '@keyword.return', '@keyword.conditional', '@keyword.repeat',
  '@keyword.exception', '@keyword.coroutine', '@keyword.type', '@label' }, { fg = p.keyword })
hl('@keyword.operator', { fg = p.keyword })
hl('@keyword.modifier', { fg = p.keyword, italic = true })
hl({ '@keyword.directive', '@keyword.directive.define', '@keyword.import' }, { fg = p.preproc })
link('@operator', 'Operator')
hl({ '@punctuation.delimiter', '@punctuation.bracket' }, { fg = p.dim })
hl('@punctuation.special', { fg = p.special })
link({ '@comment', '@comment.documentation' }, 'Comment')
hl('@comment.todo', { fg = p.type, bold = true })
hl('@module', { fg = p.type })

-- ------------------------------------------------------------------ kFS language server
-- Semantic tokens (purrTTY.Kfs.Lsp SemanticTokensProvider). @lsp.type.* sit above tree-sitter;
-- @lsp.typemod.* above those.
hl('@lsp.type.function', { fg = p.func })
hl('@lsp.typemod.function.declaration', { fg = p.func, bold = true })
hl('@lsp.typemod.function.defaultLibrary', { fg = p.builtin, bold = true })
hl('@lsp.type.macro', { fg = p.macro })
hl('@lsp.typemod.macro.declaration', { fg = p.macro, bold = true })
hl('@lsp.typemod.macro.defaultLibrary', { fg = p.const })
hl('@lsp.type.enumMember', { fg = p.const })
hl('@lsp.type.type', { fg = p.type })
hl('@lsp.typemod.type.defaultLibrary', { fg = p.type, italic = true })
hl('@lsp.type.parameter', { fg = p.param, italic = true })
hl('@lsp.type.property', { fg = p.member })
hl('@lsp.type.variable', {}) -- tree-sitter's colour stays
hl('@lsp.typemod.variable.defaultLibrary', { fg = p.builtin })
hl('@lsp.type.formatSpecifier', { fg = p.special, bold = true })

-- ------------------------------------------------------------------ diagnostics and LSP UI
hl('DiagnosticError', { fg = p.macro })
hl('DiagnosticWarn', { fg = p.type })
hl('DiagnosticInfo', { fg = p.func })
hl('DiagnosticHint', { fg = p.builtin })
hl('DiagnosticOk', { fg = p.string })
hl('DiagnosticUnderlineError', { undercurl = true, sp = p.macro })
hl('DiagnosticUnderlineWarn', { undercurl = true, sp = p.type })
hl('DiagnosticUnderlineInfo', { undercurl = true, sp = p.func })
hl('DiagnosticUnderlineHint', { undercurl = true, sp = p.builtin })
hl('LspReferenceText', { bg = p.visual })
link({ 'LspReferenceRead', 'LspReferenceWrite' }, 'LspReferenceText')
hl('LspInlayHint', { fg = p.comment, italic = true })
hl('LspCodeLens', { fg = p.comment, italic = true })

-- ------------------------------------------------------------------ terminal palette (:terminal)
local ansi = { '#2a2d42', p.macro, p.string, p.type, p.func, p.keyword, p.builtin, p.fg,
  p.line_nr, p.macro, p.string, p.type, p.func, p.keyword, p.special, '#ffffff' }
for i, c in ipairs(ansi) do vim.g['terminal_color_' .. (i - 1)] = c end
