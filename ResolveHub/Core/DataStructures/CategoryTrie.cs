using System;
using System.Collections.Generic;

namespace ResolveHub.Core.DataStructures
{
    
    public class CategoryTrie
    {
        private class TrieNode
        {
            public Dictionary<char, TrieNode> Children { get; } = new();
            public bool IsEndOfWord { get; set; }
            public string? Word { get; set; }   
        }

        private readonly TrieNode _root = new();

        public void Insert(string word)
        {
            if (string.IsNullOrWhiteSpace(word)) return;

            word = word.Trim().ToLower();
            TrieNode current = _root;

            foreach (char ch in word)
            {
                if (!current.Children.ContainsKey(ch))
                    current.Children[ch] = new TrieNode();
                current = current.Children[ch];
            }

            current.IsEndOfWord = true;
            current.Word        = word;
        }

        public List<string> AutoComplete(string prefix, int maxResults = 10)
        {
            var results = new List<string>();
            if (string.IsNullOrWhiteSpace(prefix)) return results;

            prefix = prefix.Trim().ToLower();
            TrieNode current = _root;

            foreach (char ch in prefix)
            {
                if (!current.Children.TryGetValue(ch, out TrieNode? next))
                    return results;
                current = next;
            }

            CollectWords(current, results, maxResults);
            return results;
        }

        public bool Contains(string word)
        {
            if (string.IsNullOrWhiteSpace(word)) return false;
            word = word.Trim().ToLower();
            TrieNode current = _root;
            foreach (char ch in word)
            {
                if (!current.Children.TryGetValue(ch, out TrieNode? next))
                    return false;
                current = next;
            }
            return current.IsEndOfWord;
        }

        private static void CollectWords(TrieNode node, List<string> results, int maxResults)
        {
            if (results.Count >= maxResults) return;

            if (node.IsEndOfWord && node.Word is not null)
                results.Add(node.Word);

            foreach (var child in node.Children.Values)
                CollectWords(child, results, maxResults);
        }
    }
}
