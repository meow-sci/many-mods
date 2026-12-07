-- kC highlighting with everything on, as `purr nvim` starts it: the shipped colour scheme, tree-sitter
-- (Neovim's C parser) and the language server's semantic tokens. For each probe { name, row, col }
-- in args.probes: the tree-sitter captures and semantic-token groups at that position, the group
-- that wins (the highest-priority semantic token, else the last capture) and its foreground colour.
-- Semantic tokens are read with vim.lsp.semantic_tokens.get_at_pos: headless Neovim draws no window,
-- so their extmarks (placed while drawing) never exist; the groups are those Neovim would use
-- (@lsp.typemod.<type>.<modifier> above @lsp.type.<type>).
return function(T)
  local a = T.args
  local b = vim.api.nvim_get_current_buf()
  T.attached(b)
  local r = {
    colors_name = vim.g.colors_name,
    treesitter = vim.treesitter.highlighter.active[b] ~= nil,
    syntax = vim.bo[b].syntax,
    filetype = vim.bo[b].filetype,
    probes = {},
  }
  -- Semantic tokens arrive after attach; wait until the first probe that expects one has one.
  local function tokens(row, col)
    return vim.lsp.semantic_tokens.get_at_pos(b, row, col) or {}
  end
  T.wait('semantic tokens', function() return #tokens(a.probes[1].row, a.probes[1].col) > 0 end)
  local function fg(group)
    local h = vim.api.nvim_get_hl(0, { name = group, link = false })
    return h.fg and string.format('#%06x', h.fg) or nil
  end
  for _, p in ipairs(a.probes) do
    local pos = vim.inspect_pos(b, p.row, p.col, { semantic_tokens = false, extmarks = false })
    local caps, sems = {}, {}
    for _, c in ipairs(pos.treesitter) do caps[#caps + 1] = c.capture end
    local best = nil
    for _, t in ipairs(tokens(p.row, p.col)) do
      local mods = {}
      for m, on in pairs(t.modifiers or {}) do if on then mods[#mods + 1] = m end end
      table.sort(mods)
      for _, m in ipairs(mods) do
        local g = '@lsp.typemod.' .. t.type .. '.' .. m
        sems[#sems + 1] = g
        if not best and fg(g) then best = g end
      end
      local g = '@lsp.type.' .. t.type
      sems[#sems + 1] = g
      if not best and fg(g) then best = g end
    end
    if not best then
      for i = #pos.treesitter, 1, -1 do
        local g = '@' .. pos.treesitter[i].capture
        if fg(g) then best = g break end
      end
    end
    r.probes[p.name] = { captures = caps, semantic = sems, group = best, fg = best and fg(best) or nil }
  end
  return r
end
