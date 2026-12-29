-- Marks a video watched (one URL per line in watch_later\watched.txt) when it plays to the end or past 90%,
-- so VideoLinks starts an arc's playlist at the next episode.
local file = mp.command_native({"expand-path", "~~exe_dir/watch_later/watched.txt"})
local path, pct = nil, 0
mp.register_event("file-loaded", function() path = mp.get_property("path"); pct = 0 end)
mp.observe_property("percent-pos", "number", function(_, v) if v then pct = v end end)
mp.register_event("end-file", function(e)
    if path and (e.reason == "eof" or pct >= 90) then
        local h = io.open(file, "a")
        if h then h:write(path, "\n"); h:close() end
    end
    path = nil
end)
