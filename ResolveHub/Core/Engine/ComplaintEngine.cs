using System;
using System.Collections.Generic;
using ResolveHub.Config;
using ResolveHub.Core.DataStructures;
using ResolveHub.Core.Models;

namespace ResolveHub.Core.Engine
{
    public class ComplaintEngine
    {
        private readonly ComplaintHashTable _hashTable = new(1_000);
        private readonly ComplaintMaxHeap   _heap      = new();
        private readonly CategoryTrie       _trie      = new();

        public ComplaintEngine()
        {
            string[] categories =
            [
                "water supply", "electricity", "room maintenance",
                "mess issues", "sanitation", "security",
                "laundry", "lift", "plumbing", "other"
            ];

            string[] locations =
            [
                AppSettings.HostelName.ToLowerInvariant(),
                "floor 1", "floor 2", "floor 3"
            ];

            foreach (var cat in categories) _trie.Insert(cat);
            foreach (var loc in locations)  _trie.Insert(loc);
        }

        public (bool IsNew, Complaint Complaint) Ingest(Complaint complaint)
        {
            if (complaint is null) throw new ArgumentNullException(nameof(complaint));

            bool isNew = _hashTable.InsertOrMergeDuplicate(complaint);

            if (isNew)
            {
                _heap.Insert(complaint);

                _trie.Insert(complaint.Category);
                _trie.Insert(complaint.HostelName);
            }
            else
            {
                var existing = _hashTable.Get(complaint.CompositeKey)!;
                _heap.Rebuild();
                return (false, existing);
            }

            return (true, complaint);
        }

        public void RebuildPriorityQueue() => _heap.Rebuild();

        public IReadOnlyList<Complaint> GetAllByPriority() => _heap.ToSortedList();

        public IEnumerable<Complaint> GetAll() => _hashTable.AllComplaints();

        public Complaint? PeekHighestPriority() => _heap.Peek();

        public List<string> Suggest(string prefix, int maxResults = 8) =>
            _trie.AutoComplete(prefix, maxResults);

        public Complaint? FindByKey(string compositeKey) => _hashTable.Get(compositeKey);

        public int TotalCount => _hashTable.Count;
        public int HeapSize   => _heap.Count;
    }
}
